using System;
using System.Collections.Generic;
using EK.UI.MenuSystem;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>The Play menu (game mode select): the modes first, Back at the bottom.</summary>
    public sealed class GameModeSelectAdapter : IMenuAdapter
    {
        public bool Handles(Menu menu) => menu.TryCast<MenuGameModeSelect>() != null;
        public void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, UI.Graph.NodeVtable> overrides) { }
        public bool BackLast(Menu menu) => true;
        public IList<Func<string>> TextLines(Menu menu) => null;
        public Selectable Start(Menu menu, List<Selectable> controls) => null;
        public bool Back(Menu menu) => false;
        public string Identity(Selectable s) => null;
    }
}
