namespace GuideCat
{
    /// <summary>
    /// Whether the mod's navigation owns the keyboard. With it off only Global actions are live and the
    /// game keeps every key. With it on, the game's own keyboard bindings are muted
    /// (<see cref="Game.GameKeyboardMute"/>) so its UI doesn't navigate/submit alongside ours.
    /// </summary>
    public static class FocusMode
    {
        public static bool Active { get; private set; }

        public static void Toggle() => Set(!Active);

        public static void Set(bool on)
        {
            if (on == Active) return;
            Active = on;
            Game.GameKeyboardMute.Set(on);
            Main.Log?.Log("focus mode " + (on ? "on" : "off"));
        }

        public static void Tick() => Game.GameKeyboardMute.Tick();
    }
}
