using System;
using System.Reflection;
using System.Runtime.InteropServices;
using Loadstar;
using Loadstar.Speech;

namespace GuideCat.Speech
{
    /// <summary>
    /// The speech chokepoint over Loadstar speech (<c>lv_*</c>): one context, the default queue for UI
    /// speech, and an unlimited queue for overlapping event speech. Speaks with the root-auto profile (the
    /// running screen reader, else the first synthesizer's default voice) until the voice/rate settings
    /// from WrathAccess are ported; that's a profile swap here, not a change at the call sites.
    ///
    /// Every spoken line is tapped to <see cref="Observer"/> (the dev server's /speech log) before it
    /// reaches Loadstar, so a missing or broken speech backend never hides what the mod tried to say.
    /// </summary>
    public static class SpeechManager
    {
        public const uint UiQueue = 0;

        public static SpeechContext Context { get; private set; }
        public static uint EventQueue { get; private set; }
        public static Profile Profile = Profile.Default;

        /// <summary>Sees every line before speech (Debug: the dev server's /speech tap).</summary>
        public static Action<string> Observer;

        /// <summary>Lines still reach <see cref="Observer"/> but nothing is spoken (Debug: the dev tools'
        /// background quiet, so a test run in an unfocused window stays silent).</summary>
        public static bool Muted;

        public static bool Ready => Context != null;

        /// <summary>Byte-loaded assemblies have no folder for the runtime's DllImport probing, so resolve
        /// <c>loadstar</c> to the copy in the plugin folder explicitly. Once per module generation.</summary>
        public static void InstallNativeResolver(Assembly module)
        {
            NativeLibrary.SetDllImportResolver(module, (name, asm, searchPath) =>
            {
                if (!string.Equals(name, "loadstar", StringComparison.OrdinalIgnoreCase)) return IntPtr.Zero;
                return NativeLibrary.Load(System.IO.Path.Combine(Main.ModDir, "loadstar.dll"));
            });
        }

        public static void Initialize()
        {
            if (Context != null) return;
            try
            {
                var t0 = DateTime.UtcNow;
                var ctx = SpeechContext.Open(prismPath: System.IO.Path.Combine(Main.ModDir, "prism.dll"));
                // The first tree probe runs on Loadstar's worker; give it a moment so the first line of
                // speech resolves against real voices rather than falling to the clipboard.
                while (ctx.Generation == 0 && (DateTime.UtcNow - t0).TotalMilliseconds < 2000)
                    System.Threading.Thread.Sleep(2);
                EventQueue = ctx.CreateQueue(QueueOptions.Unlimited);
                Context = ctx;

                var st = ctx.Resolve(Profile, SpeechFeature.Speak, out var voice, out var fellBack, out _);
                Main.Log?.Log("[speech] loadstar open in " + (DateTime.UtcNow - t0).TotalMilliseconds.ToString("F0")
                    + " ms; prism " + (string.IsNullOrEmpty(ctx.PrismVersion) ? "not loaded" : ctx.PrismVersion)
                    + "; voice " + (ctx.GetVoice(voice)?.Name ?? "?") + (fellBack ? " (fell back)" : "") + " " + st);
            }
            catch (DllNotFoundException e) { Main.Log?.Error("[speech] loadstar.dll not loadable from the plugin folder; no speech. " + e.Message); }
            catch (EntryPointNotFoundException e) { Main.Log?.Error("[speech] loadstar.dll is older than the binding (missing lv_* exports); no speech. " + e.Message); }
            catch (Exception e) { Main.Log?.Error("[speech] context failed to open; no speech. " + e); }
        }

        public static void Shutdown()
        {
            try { Context?.Dispose(); } catch (Exception e) { Main.Log?.Error("[speech] dispose: " + e.Message); }
            Context = null;
            Observer = null;
        }

        /// <summary>Speech + braille where the voice supports it (every UI line goes through output).</summary>
        public static void Output(string text, bool interrupt = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            Observer?.Invoke(text);
            if (Muted) return;
            Context?.Output(UiQueue, Profile, text, interrupt ? SpeakFlags.Interrupt : SpeakFlags.None, out _);
        }

        /// <summary>Overlapping event speech (several game events in one frame may speak together on a
        /// synthesizer; a screen reader is one channel and serializes them).</summary>
        public static void OutputEvent(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Observer?.Invoke(text);
            if (Muted) return;
            Context?.Output(EventQueue, Profile, text, SpeakFlags.None, out _);
        }

        public static void Silence() => Context?.Stop(UiQueue);

        /// <summary>Stop everything, queued event speech included.</summary>
        public static void SilenceAll() { Context?.Stop(UiQueue); Context?.Stop(EventQueue); }
    }
}
