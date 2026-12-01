using System;

namespace GuideCat.Modularity
{
    /// <summary>
    /// The reloadable feature module (the wotr / tbw host-module pattern): the module references the HOST
    /// assembly directly (host statics like <c>Main.Log</c> / <c>Main.ModDir</c> are its services), while
    /// the host knows the module ONLY through this interface. One implementor per module assembly; the
    /// loader instantiates it, calls <see cref="Load"/>, then <see cref="Tick"/> every frame on the Unity
    /// main thread.
    ///
    /// <see cref="IDisposable.Dispose"/> must undo every PERSISTENT effect Load created: Harmony patches
    /// (use a per-generation id), delegates handed to IL2CPP (game events), speech/audio handles, dev-server
    /// routes. Statics inside the old generation just become garbage; only hooks INTO the game or the host
    /// outlive it. The loader disposes the old generation BEFORE loading the new one (two live generations
    /// would double-subscribe and double-speak).
    ///
    /// IL2CPP rule: a module must NOT inject types into the IL2CPP domain (ClassInjector /
    /// MonoBehaviour subclasses). Injection can't be undone, so the next generation's identically named
    /// type would fail to register. Per-frame work goes through <see cref="Tick"/>.
    /// </summary>
    public interface IModModule : IDisposable
    {
        void Load();
        void Tick();
    }
}
