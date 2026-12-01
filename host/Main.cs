using System;
using System.IO;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using GuideCat.Modularity;

namespace GuideCat
{
    /// <summary>
    /// The permanent HOST: the BepInEx plugin entry. It owns only what can never hot-reload: this entry,
    /// the per-frame <see cref="Ticker"/> (an IL2CPP-injected type, which can't be unregistered, so it can't
    /// live in a reloadable module), the dev HTTP server socket, and the <see cref="ModuleLoader"/>. All
    /// features live in the byte-loaded module (<c>Module/GuideCat.Module.dll</c>), which hot-swaps via
    /// <c>POST /reload</c>. Changing host code needs a game restart, so keep it minimal.
    /// </summary>
    [BepInPlugin(Guid, "Guide Cat", Version)]
    public sealed class Plugin : BasePlugin
    {
        public const string Guid = "guidecat";
        public const string Version = "1.0.1";

        public override void Load()
        {
            Main.Log = new ModLogger(Log);
            Main.ModDir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
            try
            {
#if DEBUG
                // Dev-only in-process HTTP driver, gated behind GUIDECAT_DEV=1 / the marker file.
                // Compiled out entirely in Release.
                Dev.DevServer.Instance.Start();
#endif
                // The module loads on the first Ticker frame, not here: Load runs before Unity's first
                // scene, when much of the engine (input devices, the game's singletons) isn't up yet.
                AddComponent<Ticker>();
                Main.Log.Log("host initialized (v" + Version + ", mod dir " + Main.ModDir + ")");
            }
            catch (Exception e)
            {
                Main.Log.Error("host initialization failed: " + e);
            }
        }
    }

    /// <summary>Host statics the module uses as its services (no indirection layer, the wotr pattern).</summary>
    public static class Main
    {
        public static ModLogger Log;

        /// <summary>The plugin folder: the host dll, natives, assets\ and Module\ live here.</summary>
        public static string ModDir { get; internal set; }

        public static string ModulePath => Path.Combine(ModDir, "Module", "GuideCat.Module.dll");

        private static bool _moduleStarted;

        /// <summary>One frame, called from <see cref="Ticker.Update"/>.</summary>
        internal static void OnFrame()
        {
#if DEBUG
            // Dev-eval jobs run first and even if the module failed to load, so the driver stays usable.
            try { Dev.DevServer.Instance.Pump(); } catch (Exception e) { Log?.Error("[pump] " + e); }
#endif
            if (!_moduleStarted)
            {
                _moduleStarted = true;
                ModuleLoader.LoadInitial(ModulePath);
            }
            ModuleLoader.Tick();
        }
    }
}
