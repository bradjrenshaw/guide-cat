using System;
using UnityEngine;

namespace GuideCat
{
    /// <summary>
    /// The per-frame driver: a MonoBehaviour injected into the IL2CPP domain (BasePlugin.AddComponent
    /// registers it and parks it on BepInEx's persistent manager object, which survives scene loads).
    /// Injected types can never be unregistered, which is why this lives in the host: a reloaded module
    /// couldn't inject a second type of the same name. Anything else that needs Unity callbacks should be
    /// driven from <see cref="Main.OnFrame"/> rather than injecting its own MonoBehaviour.
    /// </summary>
    public sealed class Ticker : MonoBehaviour
    {
        public Ticker(IntPtr ptr) : base(ptr) { }

        private void Update()
        {
            try { Main.OnFrame(); }
            catch (Exception e) { Main.Log?.Error("[tick] " + e); }
        }
    }
}
