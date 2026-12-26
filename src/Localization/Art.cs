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
    }
}
