using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace GuideCat.Updates
{
    /// <summary>
    /// Asks GitHub once at startup whether a newer Guide Cat has been released, so the mod can say so
    /// (as Say the Spire 2 does). It reads the release manifest the installer itself updates from,
    /// <c>releases/latest/download/loadstone-release.json</c>: a plain download with no API rate limit,
    /// whose <c>version</c> is the latest release's. The request runs on a thread-pool thread, so the
    /// game's main thread never waits on the network; <see cref="Tick"/> speaks the result from the main
    /// thread once it is in. Any failure (offline, a timeout, an unreadable answer) is logged and
    /// otherwise silent: no update line is better than a wrong one.
    /// Nothing about the player is sent: the request carries only a generic client name.
    /// </summary>
    public static class UpdateChecker
    {
        private const string ManifestUrl = "https://github.com/bradjrenshaw/guide-cat/releases/latest/download/loadstone-release.json";
        private const string UserAgent = "GuideCat-mod";

        // Written once by the request's continuation, read on the main thread: a single reference.
        private static volatile string _newer;
        private static bool _started, _announced;

        /// <summary>Start the check (once per module load).</summary>
        public static void Run() => Run(Plugin.Version);

        /// <summary>Start the check against a given installed version.</summary>
        public static void Run(string installed)
        {
            if (_started) return;
            _started = true;
            _ = RunAsync(installed);
        }

        /// <summary>Every frame: say that an update is out, once, when the answer has arrived.</summary>
        public static void Tick()
        {
            if (_announced) return;
            var version = _newer;
            if (version == null) return;
            _announced = true;
            Tts.Speak(Loc.T("mod.update_available", new { version }));
        }

        private static async Task RunAsync(string installed)
        {
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
                {
                    http.DefaultRequestHeaders.Add("User-Agent", UserAgent);
                    var json = await http.GetStringAsync(ManifestUrl).ConfigureAwait(false);
                    string latest = null;
                    using (var doc = JsonDocument.Parse(json))
                        if (doc.RootElement.TryGetProperty("version", out var v)) latest = v.GetString();
                    if (string.IsNullOrWhiteSpace(latest))
                    {
                        Main.Log?.Log("[update] the release manifest has no version");
                        return;
                    }
                    latest = Normalize(latest);
                    if (IsNewer(latest, Normalize(installed)))
                    {
                        Main.Log?.Log("[update] update available: " + latest + " (installed " + installed + ")");
                        _newer = latest;
                    }
                    else Main.Log?.Log("[update] up to date (latest " + latest + ", installed " + installed + ")");
                }
            }
            catch (Exception e)
            {
                Main.Log?.Log("[update] check failed: " + e.Message);
            }
        }

        private static string Normalize(string version)
        {
            var t = (version ?? "").Trim();
            return t.Length > 0 && (t[0] == 'v' || t[0] == 'V') ? t.Substring(1) : t;
        }

        /// <summary>Strictly greater, comparing dot-separated numbers; a missing or non-numeric part
        /// counts as zero ("1.0.1" is newer than "1.0"; "1.0" is not newer than "1").</summary>
        public static bool IsNewer(string latest, string installed)
        {
            int[] a = Parse(latest), b = Parse(installed);
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        private static int[] Parse(string version)
        {
            var parts = (version ?? "").Split('.');
            var numbers = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++) int.TryParse(parts[i], out numbers[i]);
            return numbers;
        }
    }
}
