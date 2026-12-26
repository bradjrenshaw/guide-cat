using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace GuideCat.Localization
{
    /// <summary>
    /// Written descriptions of the game's pictures, from <c>assets/locale/&lt;lang&gt;/art.json</c>:
    /// semicolon reads the focused control's, Shift+semicolon the screen's. Keys name the picture by the
    /// game's own id where it has one, so new content has no description rather than a wrong one.
    /// </summary>
    internal static class Art
    {
        public static string Of(string key) => LocalizationManager.GetOrDefault("art", key, null);

        /// <summary>A playing card's picture, by its content id ("Defuse01": each picture has its own).</summary>
        public static string Card(string contentId) => contentId == null ? null : Of("card." + contentId);

        /// <summary>A player as drawn: their outfit, and the face in it in the color they picked.</summary>
        public static string Player(EK.Data.PlayerCustomisationData look)
        {
            var outfit = look != null ? Of("outfit." + look.AvatarId) : null;
            var face = look != null ? Face("face", look.FaceColorId) : null;
            return outfit == null ? null : face == null ? outfit : outfit + " " + face;
        }

        /// <summary>A face color in one of the face texts ("face" in an outfit, "facepicker" on its own).</summary>
        public static string Face(string key, string colorId)
        {
            var color = Of("face." + colorId);
            return color == null ? null : Of(key)?.Replace("{color}", color);
        }

        // The game's picture files, by their names. The same drawing comes in several sizes (a deck's button,
        // its icon, its info header) and those share one text.
        private static readonly (Regex Name, string Key)[] Pictures =
        {
            (new Regex("^SmallImgAttackOfTheAttacks"), "deck.AttackofTheAttacks"), // the one spelled differently
            (new Regex("^(?:ImgGameType|ImgDeckInfo|DeckIcon|BigImg|SmallImg)([A-Za-z]+)"), "deck.$1"),
            (new Regex("^(?:Icon)?(Bronze|Silver|Gold|Platinum|Emerald|Sapphire|Ruby|Diamond)Leaderboard"), "rank.$1"),
            (new Regex("^([A-Za-z]+)_Pack_(?:Preview|Thumbnail)"), "shop.$1"),
            (new Regex("^([A-Za-z]+)_Bundle_Preview_2"), "shop.$1"), // the pack's own picture again, cropped
            (new Regex("^([A-Za-z]+)_Bundle_Preview"), "shopbundle.$1"),
            (new Regex("^[A-Za-z]+_Outfit_Snowglobe"), "outfit.SnowGlobe"),
            (new Regex("^[A-Za-z]+_Outfit_([A-Za-z]+)"), "outfit.$1"),
            (new Regex("^([A-Za-z]+)_CardBack"), "cardback.$1"),
            (new Regex("^([A-Za-z]+)_Emojis"), "emojipack.$1"),
            (new Regex("^([A-Za-z]+)_Location"), "location.$1"),
        };

        private static string Sprite(string name)
        {
            foreach (var (rx, key) in Pictures)
            {
                var m = rx.Match(name);
                if (m.Success) return Of(m.Result(key));
            }
            return Of("pic." + name);
        }

        /// <summary>The described pictures showing in this part of the screen, left to right, each once.</summary>
        public static List<string> PicturesIn(Component root, System.Func<Image, bool> where = null)
        {
            var texts = new List<string>();
            if (root == null) return texts;
            var images = new List<Image>(root.GetComponentsInChildren<Image>());
            var x = images.ConvertAll(i => i.transform.position.x);
            var order = new List<int>();
            for (int i = 0; i < images.Count; i++) order.Add(i);
            order.Sort((a, b) => x[a] != x[b] ? x[a].CompareTo(x[b]) : a.CompareTo(b));
            foreach (var i in order)
            {
                var img = images[i];
                if (!img.isActiveAndEnabled || img.sprite == null || (where != null && !where(img))) continue;
                var text = Sprite(img.sprite.name);
                if (text != null && !texts.Contains(text)) texts.Add(text);
            }
            return texts;
        }

        /// <summary>All of them, one after the other, or null.</summary>
        public static string AllPictures(Component root)
        {
            var texts = PicturesIn(root);
            return texts.Count > 0 ? string.Join(" ", texts) : null;
        }

        /// <summary>The first described picture on a control or in its card, or null.</summary>
        public static string Picture(Component root)
        {
            var texts = PicturesIn(root);
            return texts.Count > 0 ? texts[0] : null;
        }
    }
}
