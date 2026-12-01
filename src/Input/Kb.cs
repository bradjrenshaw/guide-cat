using System.Text;
using UnityEngine.InputSystem;

namespace GuideCat.Input
{
    /// <summary>
    /// The one place the mod reads the physical keyboard. EK2 runs on Unity's Input System (wotr polled
    /// the legacy <c>UnityEngine.Input</c>, which throws when a build disables the old backend).
    ///
    /// Edges are the mod's own: <see cref="Tick"/> snapshots the keyboard's state bits once per frame
    /// (straight from the device's state memory), and Pressed/Released compare that snapshot with the
    /// previous frame's. The Input System's own <c>wasPressedThisFrame</c> is tied to its internal update
    /// step and proved unreliable while the window is unfocused (a press landed, but never counted as
    /// "this frame" by the time our tick ran). Sampling once per frame means a press is seen as long as
    /// the key is down for at least one frame.
    /// </summary>
    public static unsafe class Kb
    {
        private const int Bytes = 32; // the keyboard state block is 128 bits today; headroom
        private static readonly byte[] _now = new byte[Bytes];
        private static readonly byte[] _prev = new byte[Bytes];
        private static readonly int[] _bit = new int[256]; // bit index per Key value, -1 = unknown
        private static int _bitsFor = -1; // deviceId the bit table was built for

        /// <summary>Snapshot the keyboard for this frame. Call once, before anything reads keys.</summary>
        public static void Tick()
        {
            System.Array.Copy(_now, _prev, Bytes);
            var kb = Keyboard.current;
            if (kb == null) { System.Array.Clear(_now, 0, Bytes); return; }
            if (_bitsFor != kb.deviceId) BuildBitTable(kb);
            int size = (int)System.Math.Min(Bytes, (kb.stateBlock.sizeInBits + 7) / 8);
            byte* cur = (byte*)kb.currentStatePtr + kb.stateBlock.byteOffset;
            for (int i = 0; i < size; i++) _now[i] = cur[i];
        }

        private static void BuildBitTable(Keyboard kb)
        {
            for (int i = 0; i < _bit.Length; i++) _bit[i] = -1;
            foreach (Key k in System.Enum.GetValues(typeof(Key)))
            {
                if (k == Key.None || (int)k >= _bit.Length) continue;
                try
                {
                    var c = kb[k];
                    if (c == null) continue;
                    _bit[(int)k] = (int)((c.stateBlock.byteOffset - kb.stateBlock.byteOffset) * 8 + c.stateBlock.bitOffset);
                }
                catch { }
            }
            _bitsFor = kb.deviceId;
        }

        private static bool Bit(byte[] buf, Key key)
        {
            int k = (int)key;
            if (k <= 0 || k >= _bit.Length) return false;
            int b = _bit[k];
            if (b < 0 || b / 8 >= Bytes) return false;
            return (buf[b / 8] & (1 << (b % 8))) != 0;
        }

        public static bool Down(Key key) => Bit(_now, key);
        public static bool Pressed(Key key) => Bit(_now, key) && !Bit(_prev, key);
        public static bool Released(Key key) => !Bit(_now, key) && Bit(_prev, key);

        public static bool Ctrl => Down(Key.LeftCtrl) || Down(Key.RightCtrl);
        public static bool Shift => Down(Key.LeftShift) || Down(Key.RightShift);
        public static bool Alt => Down(Key.LeftAlt) || Down(Key.RightAlt);

        private static readonly StringBuilder _typed = new StringBuilder();

        /// <summary>The printable characters typed this frame, for type-ahead: letters (cased by Shift)
        /// and space, in key order. Built from key presses (no text-event delegate to hand into IL2CPP, so
        /// nothing to unhook on a module reload). Letters map by key position (US layout).</summary>
        public static string TypedThisFrame()
        {
            _typed.Clear();
            bool shift = Shift;
            for (var k = Key.A; k <= Key.Z; k++)
                if (Pressed(k)) _typed.Append((char)((shift ? 'A' : 'a') + (k - Key.A)));
            if (Pressed(Key.Space)) _typed.Append(' ');
            return _typed.ToString();
        }
    }
}
