namespace GuideCat
{
    /// <summary>
    /// UI feedback sounds the navigator plays (focus hover). wotr routed these through the game's own UI
    /// sound bank; EK2's equivalent isn't wired yet, so this is silent for now. Hook it to the game's audio
    /// (or a Loadstar source) once we know which UI cues EK2 has.
    /// </summary>
    public static class UiSound
    {
        public static void Hover() { }
    }
}
