using BepInEx.Logging;

namespace GuideCat
{
    /// <summary>
    /// The mod's logger: writes through the plugin's BepInEx log source, which lands in
    /// <c>&lt;Game&gt;\BepInEx\LogOutput.log</c> (and the console, when enabled). Same Log/Warning/Error
    /// surface as wotr's ModLogger, so ported call sites (<c>Main.Log?.Log(...)</c>) are unchanged.
    /// </summary>
    public sealed class ModLogger
    {
        private readonly ManualLogSource _source;

        public ModLogger(ManualLogSource source) { _source = source; }

        public void Log(string message) => _source.LogInfo(message);
        public void Warning(string message) => _source.LogWarning(message);
        public void Error(string message) => _source.LogError(message);
    }
}
