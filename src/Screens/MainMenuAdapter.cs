using System;
using System.Collections.Generic;
using EK.UI.MenuSystem;
using GuideCat.Game;
using GuideCat.UI;
using GuideCat.UI.Graph;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>
    /// The main menu's top-corner "X" quits the game (it asks "Are you sure you want to leave?"): read it
    /// as "Quit game" rather than a "Close" that sounds harmless. The whole menu is one vertical list.
    /// </summary>
    public sealed class MainMenuAdapter : IMenuAdapter
    {
        public bool Handles(Menu menu) => menu.TryCast<MenuMainMenu>() != null;

        public void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, NodeVtable> overrides)
        {
            foreach (var c in controls)
            {
                if (!c.gameObject.name.ToLowerInvariant().Contains("close")) continue;
                var s = c;
                overrides[s.Pointer] = new NodeVtable
                {
                    Announcements = new[] { new NodeAnnouncement(() => Loc.T("mainmenu.quit"), kind: AnnouncementKinds.Label) },
                    ControlType = ControlTypes.Button,
                    HoverSound = () => GameUi.Select(s),
                    OnActivate = () => { GameUi.Select(s); GameUi.Submit(s); },
                };
            }
        }

        // One vertical list, top to bottom: Quit game, Profile, Play, ... Shop.
        public bool Vertical(Menu menu) => true;

        public IList<Func<string>> TextLines(Menu menu) => null;
        public Selectable Start(Menu menu, List<Selectable> controls) => null;
        public bool Back(Menu menu) => false;
        public string Identity(Selectable s) => null;
    }
}
