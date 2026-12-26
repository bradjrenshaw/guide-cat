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
    }
}
