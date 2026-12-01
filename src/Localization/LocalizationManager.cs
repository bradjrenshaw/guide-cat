using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace GuideCat.Localization
{
    /// <summary>
    /// Loads the mod's own speech strings from JSON locale files and resolves them for <see cref="Message"/>
    /// (sets <see cref="Message.LocalizationResolver"/>). One file per table under
    /// <c>assets/locale/&lt;lang&gt;/&lt;table&gt;.json</c>, a flat <c>{ "key": "template with {vars}" }</c>
    /// (the SayTheSpire2 / WrathAccess layout). The language follows the GAME's current I2 Localization
    /// language code ("en", "de", "pt-BR", ...); English is always loaded as the fallback, so a missing or
    /// untranslated key reads in English rather than as a raw key.
    ///
    /// The game's language can change mid-session from its settings, so it is polled every frame
    /// (<see cref="Tick"/>) and the tables reload when it changes. Game CONTENT (card names, rules text) is
    /// already localized by the game; this covers only the mod's own glue/role/structural text.
    /// Uses System.Text.Json: the game's IL2CPP Newtonsoft.Json proxy shares Newtonsoft's assembly name,
    /// so a real Newtonsoft would collide with it.
    /// </summary>
    public static class LocalizationManager
    {
        private const string Fallback = "en";

        private static readonly Dictionary<string, Dictionary<string, string>> _tables =
            new Dictionary<string, Dictionary<string, string>>();
        private static readonly Dictionary<string, Dictionary<string, string>> _fallbackTables =
            new Dictionary<string, Dictionary<string, string>>();
        private static string _language = Fallback;

        public static string Language => _language;

        private static string Root => Path.Combine(Main.ModDir, "assets", "locale");

        public static void Initialize()
        {
            _tables.Clear();
            LoadLanguage(Fallback, _fallbackTables);
            _language = CurrentGameLanguage();
            if (_language != Fallback) LoadLanguage(_language, _tables);
            Message.LocalizationResolver = Get;
            Main.Log?.Log("[loc] initialized, language " + _language);
        }

        /// <summary>Re-read every table from disk (the dev /assets route: edit ui.json, no rebuild).</summary>
        public static void Reload()
        {
            LoadLanguage(Fallback, _fallbackTables);
            _tables.Clear();
            if (_language != Fallback) LoadLanguage(_language, _tables);
        }

        public static void Tick()
        {
            var lang = CurrentGameLanguage();
            if (lang == _language) return;
            _language = lang;
            _tables.Clear();
            if (lang != Fallback) LoadLanguage(lang, _tables);
            Main.Log?.Log("[loc] language changed to " + lang);
        }

        /// <summary>Current language, else English. Null only when BOTH lack the key (a dev error, logged;
        /// <see cref="Message"/> then falls back to the raw key).</summary>
        public static string Get(string table, string key)
        {
            var v = Lookup(table, key);
            if (v == null) Main.Log?.Warning("[loc] missing string: " + table + "." + key);
            return v;
        }

        /// <summary>Like <see cref="Get"/> but quiet, returning <paramref name="fallback"/> instead of null.</summary>
        public static string GetOrDefault(string table, string key, string fallback) => Lookup(table, key) ?? fallback;

        private static string Lookup(string table, string key)
        {
            if (_language != Fallback
                && _tables.TryGetValue(table, out var t) && t.TryGetValue(key, out var v))
                return v;
            if (_fallbackTables.TryGetValue(table, out var ft) && ft.TryGetValue(key, out var fv))
                return fv;
            return null;
        }

        // I2 may not be initialized at module load: English until the per-frame poll sees a real code.
        private static string CurrentGameLanguage()
        {
            try
            {
                var code = I2.Loc.LocalizationManager.CurrentLanguageCode;
                return string.IsNullOrEmpty(code) ? Fallback : code;
            }
            catch { return Fallback; }
        }

        private static void LoadLanguage(string lang, Dictionary<string, Dictionary<string, string>> target)
        {
            target.Clear();
            // I2 reports regional codes ("en-GB", "pt-BR"): use the exact folder when one exists, else the
            // base language's ("en", "pt").
            var dir = Path.Combine(Root, lang);
            int dash = lang.IndexOf('-');
            if (!Directory.Exists(dir) && dash > 0) dir = Path.Combine(Root, lang.Substring(0, dash));
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    var table = Path.GetFileNameWithoutExtension(file);
                    var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file),
                        new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                    if (entries != null) target[table] = entries;
                }
                catch (Exception e) { Main.Log?.Error("[loc] failed to load " + file + ": " + e.Message); }
            }
        }
    }
}
