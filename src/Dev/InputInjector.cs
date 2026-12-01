#if DEBUG
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace GuideCat.DevTools
{
    /// <summary>
    /// Dev-only input injection through the GAME'S REAL INPUT PATH: builds raw Input System state events for
    /// the actual keyboard/mouse devices and queues them with <c>InputSystem.QueueEvent</c>, so the game's
    /// EventSystem, menu focus rules and action maps (and the mod's own key polling) see exactly what they'd
    /// see from hardware. This replaces calling button <c>Press()</c> methods directly, which skipped the
    /// game's own input gating.
    ///
    /// Events are built by hand (no generic QueueStateEvent: its IL2CPP instantiations may not exist):
    /// copy the device's current state, flip the bits we need, wrap it in a StateEvent ('STAT') header. A
    /// press is spread over frames (down now, up a few frames later), scheduled and ticked from the module.
    /// </summary>
    public static unsafe class InputInjector
    {
        private static readonly List<KeyValuePair<int, Action>> _scheduled = new List<KeyValuePair<int, Action>>();

        /// <summary>Run actions whose frame has come. Ticked by ModuleMain.</summary>
        private static bool? _wasFocused; // null until the first tick: no reset on module load, only on a real focus change

        public static void Tick()
        {
            // IgnoreFocus keeps the keyboard alive in the background, but keys held while focus left (the
            // Alt/Win of an Alt+Tab) never get their key-up: everything bound without that modifier goes
            // dead. Do what the Input System's default would: reset the keyboard state on focus loss.
            bool focused = Application.isFocused;
            if (_wasFocused == true && !focused) ResetKeyboard();
            _wasFocused = focused;

            int now = Time.frameCount;
            for (int i = 0; i < _scheduled.Count; i++)
            {
                if (_scheduled[i].Key > now) continue;
                var act = _scheduled[i].Value;
                _scheduled.RemoveAt(i--);
                try { act(); } catch (Exception e) { Main.Log?.Error("[inject] " + e.Message); }
            }
        }

        public static void Clear() => _scheduled.Clear();

        private static void At(int framesFromNow, Action act)
            => _scheduled.Add(new KeyValuePair<int, Action>(Time.frameCount + framesFromNow, act));

        private static int FourCC(string s) => (s[0] << 24) | (s[1] << 16) | (s[2] << 8) | s[3];

        /// <summary>Queue a state event for <paramref name="device"/>: its current state with
        /// <paramref name="modify"/> applied (pointer to the device's state bytes, offsets relative to it).</summary>
        private static void QueueState(InputDevice device, Action<IntPtr> modify)
        {
            uint devOffset = device.stateBlock.byteOffset;
            int size = (int)((device.stateBlock.sizeInBits + 7) / 8);
            const int Header = 24; // InputEvent (type, size, deviceId, time, eventId: 20 bytes) + stateFormat FourCC
            int total = (Header + size + 3) & ~3; // events are 4-byte aligned
            byte* buf = stackalloc byte[total];
            for (int i = 0; i < total; i++) buf[i] = 0;

            byte* cur = (byte*)device.currentStatePtr + devOffset;
            for (int i = 0; i < size; i++) buf[Header + i] = cur[i];
            modify((IntPtr)(buf + Header));

            *(int*)(buf + 0) = FourCC("STAT");
            *(ushort*)(buf + 4) = (ushort)total;
            *(ushort*)(buf + 6) = (ushort)device.deviceId;
            // The event's time field is the Input System's INTERNAL clock (InputRuntime.currentTime), which
            // hardware events are stamped with. It can run ahead of realtime (InputState.currentTime /
            // Time.realtimeSinceStartup) by InputRuntime.s_CurrentTimeOffsetToRealtimeSinceStartup (18 s was
            // measured). A state event older than the device's last update is dropped as outdated, so an
            // event stamped with realtime was ignored for that long after every real key press.
            *(double*)(buf + 8) = InputRuntime.s_Instance.currentTime;
            *(int*)(buf + 16) = 0;
            *(int*)(buf + 20) = FourCC(device.stateBlock.format.ToString());
            InputSystem.QueueEvent(new InputEventPtr((InputEvent*)buf));
        }

        // Offset of a control's state within its device's state block.
        private static int Rel(InputDevice device, InputControl c) => (int)(c.stateBlock.byteOffset - device.stateBlock.byteOffset);

        // Bit offsets can exceed 7: the keyboard is one 128-bit field at byte 0 (DownArrow is bit 64).
        private static void SetBit(IntPtr state, InputDevice device, InputControl c, bool on)
        {
            uint bit = c.stateBlock.bitOffset;
            byte* p = (byte*)state + Rel(device, c) + (int)(bit / 8);
            byte mask = (byte)(1 << (int)(bit % 8));
            if (on) *p |= mask; else *p &= (byte)~mask;
        }

        // ---- keyboard ----

        /// <summary>Press and release <paramref name="key"/> with optional held modifiers.</summary>
        public static string Key(Key key, bool ctrl = false, bool shift = false, bool alt = false, int holdFrames = 6)
        {
            var kb = Keyboard.current;
            if (kb == null) return "no keyboard";
            var keys = new List<Key>();
            if (ctrl) keys.Add(UnityEngine.InputSystem.Key.LeftCtrl);
            if (shift) keys.Add(UnityEngine.InputSystem.Key.LeftShift);
            if (alt) keys.Add(UnityEngine.InputSystem.Key.LeftAlt);
            keys.Add(key);

            QueueState(kb, s => { foreach (var k in keys) SetBit(s, kb, kb[k], true); });
            At(holdFrames, () => QueueState(kb, s => { foreach (var k in keys) SetBit(s, kb, kb[k], false); }));
            return "key " + (ctrl ? "Ctrl+" : "") + (shift ? "Shift+" : "") + (alt ? "Alt+" : "") + key;
        }

        // ---- mouse ----

        /// <summary>Move the mouse to a screen point (pixels, origin bottom-left), then click it.</summary>
        public static string Click(Vector2 screen, int button = 0)
        {
            var m = Mouse.current;
            if (m == null) return "no mouse";
            var btn = button == 1 ? m.rightButton : m.leftButton;
            Action<IntPtr, bool> write = (s, down) =>
            {
                *(Vector2*)((byte*)s + Rel(m, m.position)) = screen;
                *(Vector2*)((byte*)s + Rel(m, m.delta)) = Vector2.zero;
                SetBit(s, m, btn, down);
            };
            QueueState(m, s => write(s, false)); // hover first, so the UI sees an enter before the press
            At(2, () => QueueState(m, s => write(s, true)));
            At(5, () => QueueState(m, s => write(s, false)));
            return "click " + screen;
        }

        /// <summary>The screen point (pixels, origin bottom-left) at the center of a UI element.</summary>
        public static Vector2? ScreenCenter(GameObject go)
        {
            var rt = go.GetComponent<RectTransform>();
            if (rt == null) return null;
            var canvas = go.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) cam = canvas.rootCanvas.worldCamera;
            var world = rt.TransformPoint(rt.rect.center);
            return RectTransformUtility.WorldToScreenPoint(cam, world);
        }

        /// <summary>Release every key on the keyboard device (stuck keys after a focus change).</summary>
        public static string ResetKeyboard()
        {
            var kb = Keyboard.current;
            if (kb == null) return "no keyboard";
            InputSystem.ResetDevice(kb);
            return "keyboard reset";
        }

        // ---- background ----

        /// <summary>Keep input devices live while the window is unfocused, so the dev driver can work the
        /// game while the developer is in other windows. The Input System's default
        /// (ResetAndDisableNonBackgroundDevices) disables the keyboard on focus loss; IgnoreFocus stops
        /// that, and devices already disabled are re-enabled. Dev-only: players keep the default.</summary>
        public static string EnsureBackgroundInput()
        {
            var settings = InputSystem.settings;
            if (settings.backgroundBehavior != InputSettings.BackgroundBehavior.IgnoreFocus)
                settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            int enabled = 0;
            foreach (var d in InputSystem.devices)
                if (!d.enabled) { InputSystem.EnableDevice(d); enabled++; }
            return "background input on (" + enabled + " devices re-enabled)";
        }
    }
}
#endif
