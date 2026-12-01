namespace GuideCat
{
    /// <summary>
    /// The call-site facade over <see cref="Speech.SpeechManager"/>. Keeps the two house rules at the
    /// boundary: rich text is stripped (game labels are TextMeshPro markup), and speech NEVER interrupts by
    /// default (queued speech is the SayTheSpire preference). Routed through Output (speech + braille).
    /// </summary>
    public static class Tts
    {
        public static void Speak(string text, bool interrupt = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            text = TextUtil.StripRichText(text);
            if (string.IsNullOrEmpty(text)) return;
            Speech.SpeechManager.Output(text, interrupt);
        }

        public static void Stop() => Speech.SpeechManager.Silence();
    }
}
