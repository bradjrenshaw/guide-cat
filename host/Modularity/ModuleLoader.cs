using System;
using System.IO;
using System.Reflection;

namespace GuideCat.Modularity
{
    /// <summary>
    /// Loads and hot-swaps the feature module (<c>Module/GuideCat.Module.dll</c> under the plugin folder).
    /// The dll is loaded FROM BYTES so the file is never locked: rebuilding and copying it while the game
    /// runs is safe, and <see cref="Reload"/> swaps generations without a restart.
    ///
    /// On CoreCLR (BepInEx 6 IL2CPP) every <c>Assembly.Load(byte[])</c> gets its own anonymous load
    /// context, so a reload always yields a fresh assembly, unlike Mono's bind-by-simple-name trap that
    /// wotr's timestamped AssemblyName works around. We still compare file contents and refuse a reload of
    /// an unchanged image, because re-running Load against live game hooks is never what you want. Old
    /// generations stay in memory (the anonymous contexts aren't collectible), which is fine for a dev loop.
    /// </summary>
    public static class ModuleLoader
    {
        public static Assembly CurrentAssembly { get; private set; }

        /// <summary>The raw image of the current generation (byte-loaded assemblies have no file
        /// Location, so the dev evaluator references the module through this).</summary>
        public static byte[] CurrentImage { get; private set; }

        public static int Generation { get; private set; }

        private static IModModule _module;
        private static string _path;

        /// <summary>Load the initial generation. False (logged) when the dll is missing: the host then
        /// idles, which keeps the failure diagnosable rather than fatal.</summary>
        public static bool LoadInitial(string modulePath)
        {
            _path = modulePath;
            return LoadGeneration();
        }

        /// <summary>Dispose the current generation and load a fresh one from the same path.</summary>
        public static string Reload()
        {
            byte[] candidate;
            try { candidate = File.ReadAllBytes(_path); }
            catch (Exception e) { return "[reload failed] cannot read " + _path + ": " + e.Message + "\n"; }
            if (CurrentImage != null && SameBytes(candidate, CurrentImage))
                return "module: gen " + Generation + " unchanged - rebuild the module before reloading\n";

            DisposeCurrent();
            bool ok = LoadGeneration(candidate);
            return ok ? Describe() : "[reload failed] see LogOutput.log\n";
        }

        public static void Tick()
        {
            try { _module?.Tick(); }
            catch (Exception e) { Main.Log?.Error("[module tick] " + e); }
        }

        public static string Describe()
        {
            if (_module == null) return "module: none loaded\n";
            return "module: gen " + Generation
                + "\nassembly: " + CurrentAssembly?.GetName().Name
                + "\nfile: " + _path + " (written " + SafeWriteTime(_path) + ")\n";
        }

        private static string SafeWriteTime(string p)
        {
            try { return File.GetLastWriteTime(p).ToString("yyyy-MM-dd HH:mm:ss"); }
            catch { return "?"; }
        }

        private static bool SameBytes(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);

        private static void DisposeCurrent()
        {
            if (_module == null) return;
            try { _module.Dispose(); }
            catch (Exception e) { Main.Log?.Error("[module dispose] " + e); }
            _module = null;
        }

        private static bool LoadGeneration(byte[] bytes = null)
        {
            try
            {
                if (bytes == null)
                {
                    if (!File.Exists(_path))
                    {
                        Main.Log?.Error("[module] not found: " + _path);
                        return false;
                    }
                    bytes = File.ReadAllBytes(_path);
                }

                var asm = Assembly.Load(bytes);
                Type impl = null;
                foreach (var t in asm.GetTypes())
                    if (typeof(IModModule).IsAssignableFrom(t) && !t.IsAbstract) { impl = t; break; }
                if (impl == null)
                {
                    Main.Log?.Error("[module] no IModModule implementor in " + asm.GetName().Name);
                    return false;
                }

                var module = (IModModule)Activator.CreateInstance(impl);
                Generation++;
                CurrentAssembly = asm;
                CurrentImage = bytes;
                _module = module;
                module.Load();
                Main.Log?.Log("[module] gen " + Generation + " loaded");
                return true;
            }
            catch (Exception e)
            {
                Main.Log?.Error("[module load] " + e);
                return false;
            }
        }
    }
}
