using System.Collections.Generic;
using System.Globalization;

namespace GuideCat.Game
{
    /// <summary>
    /// Card text from the game's own data and localization. A card face is rendered art (no text objects),
    /// so names come from the data store: <c>CardContent</c> (by content id, e.g. "Defuse01") carries its
    /// title key ("CardsRules/DefuseTitle"); the rules live beside it under the same stem
    /// ("CardsRules/DefuseRules", "CardsRules/DefuseExtendedRules"). Everything goes through the game's I2
    /// localization, so it follows the game's language.
    /// </summary>
    public static class CardText
    {
        private static EK.DataStore.ExplodingKittensDataStore DataStore()
        {
            var app = UnityEngine.Object.FindObjectOfType<EK.AppController>();
            return app != null ? app.DataStore : null;
        }

        private static readonly Dictionary<string, EK.DataStore.CardContent> _cache = new Dictionary<string, EK.DataStore.CardContent>();

        public static EK.DataStore.CardContent Content(string contentId)
        {
            if (string.IsNullOrEmpty(contentId)) return null;
            if (_cache.TryGetValue(contentId, out var c)) return c;
            var ds = DataStore();
            c = ds != null ? ds.GetCardContent(contentId) : null;
            if (c != null) _cache[contentId] = c;
            return c;
        }

        /// <summary>A game term's translation, or null when the term doesn't exist (I2 hands back the
        /// key or an empty string then).</summary>
        public static string Term(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            var t = I2.Loc.LocalizationManager.GetTranslation(key);
            if (string.IsNullOrWhiteSpace(t) || t == key) return null;
            return GameUi.Clean(t);
        }

        // "CardsRules/DefuseTitle" -> "CardsRules/Defuse"
        private static string Stem(string titleKey)
            => titleKey != null && titleKey.EndsWith("Title") ? titleKey.Substring(0, titleKey.Length - "Title".Length) : null;

        public static string Name(string contentId)
        {
            var c = Content(contentId);
            if (c == null) return null;
            return Readable(Term(c.CardTitleKey) ?? c.CardTitle);
        }

        /// <summary>The one-line rule ("Privately view the top three cards of the draw pile.").</summary>
        public static string Rules(string contentId)
        {
            var c = Content(contentId);
            var stem = c != null ? Stem(c.CardTitleKey) : null;
            return (stem != null ? Term(stem + "Rules") : null) ?? CatRules(contentId, "CardsRules/CatCardRules");
        }

        // The five cat cards (Tacocat, Cattermelon, ...) have no rules of their own: they share the cat-card
        // text, whose {0} is the card's name ("Play two {0} as a pair ...").
        private static string CatRules(string contentId, string key)
        {
            if (contentId == null || !contentId.StartsWith("Cat")) return null;
            var template = Term(key);
            if (template == null) return null;
            try { return string.Format(template, Name(contentId)); }
            catch (System.FormatException) { return template; }
        }

        /// <summary>The full rules the game's card inspect panel shows, falling back to the one-liner.</summary>
        public static string ExtendedRules(string contentId)
        {
            var c = Content(contentId);
            var stem = c != null ? Stem(c.CardTitleKey) : null;
            return (stem != null ? Term(stem + "ExtendedRules") : null)
                   ?? CatRules(contentId, "CardsRules/CatCardExtendedRules") ?? Rules(contentId);
        }

        /// <summary>The joke line printed on the card ("Via catnip sandwiches.").</summary>
        public static string Flavour(string contentId)
        {
            var c = Content(contentId);
            if (c == null) return null;
            return Term(c.CardDescriptionKey) ?? (string.IsNullOrWhiteSpace(c.CardDescription) ? null : GameUi.Clean(c.CardDescription));
        }

        private static readonly System.Text.RegularExpressions.Regex SpriteTag =
            new System.Text.RegularExpressions.Regex(@"<sprite name=""?([^"">]+)""?\s*>", System.Text.RegularExpressions.RegexOptions.Compiled);
        private static readonly Dictionary<string, string> _iconNames = new Dictionary<string, string>();

        /// <summary>The game's info banners name cards with inline icons (&lt;sprite name="CardIcon_BeardCat"&gt;),
        /// which strip to nothing ("Karen stole a  from you"). Replace each with the card's name: icon names
        /// are CardContent.GetFullCardIconName() of the cards in play; combo icons read as "a pair" etc.</summary>
        public static string ReplaceCardIcons(string text)
        {
            if (string.IsNullOrEmpty(text) || !text.Contains("<sprite")) return text;
            // An icon set right against the next word ("the <sprite>back in the deck") gets a space.
            return SpriteTag.Replace(text, m =>
            {
                var name = IconName(m.Groups[1].Value) ?? "";
                int after = m.Index + m.Length;
                if (name.Length > 0 && after < text.Length && char.IsLetterOrDigit(text[after])) name += " ";
                return name;
            });
        }

        private static string IconName(string sprite)
        {
            if (sprite.StartsWith("CardIcon_Combo"))
                return Loc.T("card.icon_" + sprite.Substring("CardIcon_".Length).ToLowerInvariant());
            if (!_iconNames.ContainsKey(sprite))
            {
                var cards = Table.Data?.m_GameCards;
                if (cards != null)
                    foreach (var kv in cards)
                    {
                        var c = Content(kv.Value.CardContentId);
                        if (c == null) continue;
                        string full;
                        try { full = c.GetFullCardIconName(); } catch { continue; }
                        if (full != null && !_iconNames.ContainsKey(full)) _iconNames[full] = Name(kv.Value.CardContentId);
                    }
            }
            if (_iconNames.TryGetValue(sprite, out var name)) return name;
            // Unknown icon: its name split into words ("CardIcon_SuperSkip" -> "Super Skip").
            var bare = sprite.StartsWith("CardIcon_") ? sprite.Substring("CardIcon_".Length) : sprite;
            return System.Text.RegularExpressions.Regex.Replace(bare, "(?<=[a-z0-9])(?=[A-Z])", " ");
        }

        /// <summary>Card titles are localized in display capitals ("SEE THE FUTURE (3X)"), which screen
        /// readers may spell out letter by letter. All-caps text becomes title case in the game's culture.</summary>
        public static string Readable(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            bool hasLower = false, hasUpper = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                // A multiplier's small x doesn't make a title mixed case ("PREVEDI IL FUTURO (3x)").
                if (ch == 'x' && i > 0 && char.IsDigit(text[i - 1])) continue;
                if (char.IsLower(ch)) hasLower = true;
                else if (char.IsUpper(ch)) hasUpper = true;
            }
            if (!hasUpper || hasLower) return text;
            CultureInfo culture;
            try { culture = CultureInfo.GetCultureInfo(I2.Loc.LocalizationManager.CurrentLanguageCode); }
            catch { culture = CultureInfo.InvariantCulture; }
            var titled = culture.TextInfo.ToTitleCase(text.ToLower(culture));
            // A multiplier keeps its small x: "Attack (2x)", not "(2X)".
            return System.Text.RegularExpressions.Regex.Replace(titled, @"(\d)X\b", "$1x");
        }
    }
}
