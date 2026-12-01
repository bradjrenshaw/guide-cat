namespace GuideCat.Input
{
    /// <summary>
    /// The input layer an action belongs to. Screens declare which categories they use
    /// (<see cref="GuideCat.Screens.Screen.InputCategories"/>, in priority order) and the live set is the
    /// union over the active screens, walked focus-first, plus <see cref="Global"/>, which is always on.
    /// An identical chord bound in two live categories resolves to the higher-priority one (shadowing), so
    /// conflict prevention only applies WITHIN a category. (Ported from WrathAccess; its game-specific
    /// layers are dropped. Add EK2 layers here as screens need them, e.g. a board/table category.)
    /// </summary>
    public enum InputCategory
    {
        /// <summary>Always live, even when focus mode is off (focus toggle, mod menu).</summary>
        Global,
        /// <summary>Screen/menu navigation: live when the focused screen declares it.</summary>
        UI,
        /// <summary>In-game table keys (hand, board, review): declared by in-game screens.</summary>
        Game,
    }
}
