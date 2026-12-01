namespace GuideCat
{
    /// <summary>
    /// Shorthand for the mod's spoken/user-facing strings. RULE: every string the mod speaks or displays
    /// MUST come from the locale tables — speech/UI text from <c>assets/locale/&lt;lang&gt;/ui.json</c>
    /// (via this helper or <see cref="Message.Localized"/>), settings labels via
    /// <c>Setting.LocalizationKey</c> + <c>settings.json</c>. Never hardcode English in a Speak call or a
    /// label. The one exception is debug-only tooling (Player.log dumps, dev hotkeys).
    /// </summary>
    internal static class Loc
    {
        public static string T(string key) => Message.Localized("ui", key).Resolve();
        public static string T(string key, object args) => Message.Localized("ui", key, args).Resolve();

        /// <summary>A counted string: "key_one" when <paramref name="count"/> is 1 and that variant exists,
        /// else "key" ("Under 1 card" / "Under 3 cards").</summary>
        public static string N(string key, int count, object args)
        {
            if (count == 1 && Localization.LocalizationManager.GetOrDefault("ui", key + "_one", null) != null)
                return T(key + "_one", args);
            return T(key, args);
        }

        /// <summary>A sentence about a player that the language may word differently when that player is
        /// you: "key" + <paramref name="suffix"/> when <paramref name="applies"/> and the locale has it,
        /// else "key". English needs none ("{name} played {card}" reads right with "You"); a language that
        /// conjugates has "event.played_you" ("Du hast {card} gespielt").</summary>
        public static string Variant(string key, string suffix, bool applies, object args)
        {
            if (applies && Localization.LocalizationManager.GetOrDefault("ui", key + suffix, null) != null)
                return T(key + suffix, args);
            return T(key, args);
        }

        /// <summary><see cref="Variant"/> for the usual case: the sentence's subject is you ("_you").</summary>
        public static string You(string key, bool isYou, object args) => Variant(key, "_you", isYou, args);

        /// <summary>A position as an ordinal ("1st", "22nd", "13th"), by the locale's ordinal.* patterns. A
        /// locale may spell single numbers out of pattern with "ordinal.exact.N" (French "1er").</summary>
        public static string Ordinal(int n)
        {
            var exact = Localization.LocalizationManager.GetOrDefault("ui", "ordinal.exact." + n, null);
            if (exact != null) return exact;
            int t = n % 100, u = n % 10;
            string key = t >= 11 && t <= 13 ? "ordinal.other" : u == 1 ? "ordinal.one" : u == 2 ? "ordinal.two" : u == 3 ? "ordinal.few" : "ordinal.other";
            return T(key, new { n });
        }
    }
}
