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
    /// The title screen ("press to start") is one full-screen button (ClickToStartBackground, no label of
    /// its own) under a separate "Start Game" text in ClickToStartPanel. Read it as a single
    /// "Start Game, button"; the copyright line and the stray text item go.
    /// </summary>
    public sealed class TitleScreenAdapter : IMenuAdapter
    {
        public bool Handles(Menu menu) => menu.TryCast<MenuTitleScreen>() != null;

        public void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, NodeVtable> overrides)
        {
            var start = controls.Find(c => c.name == "ClickToStartBackground");
            if (start == null) return;
            controls.RemoveAll(c => c.Pointer != start.Pointer);
            overrides[start.Pointer] = new NodeVtable
            {
                Announcements = new[] { new NodeAnnouncement(() => StartText(menu) ?? Loc.T("title.start_game"), kind: AnnouncementKinds.Label) },
                ControlType = ControlTypes.Button,
                OnActivate = () => GameUi.Submit(start),
            };
        }

        private static string StartText(Menu menu)
        {
            foreach (var t in menu.GetComponentsInChildren<TMPro.TMP_Text>(false))
                if (t.transform.parent != null && t.transform.parent.name == "ClickToStartPanel")
                {
                    var s = GameUi.Clean(t.text);
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
            return null;
        }

        public IList<Func<string>> TextLines(Menu menu) => new List<Func<string>>();
        public Selectable Start(Menu menu, List<Selectable> controls) => controls.Count > 0 ? controls[0] : null;
        public bool Back(Menu menu) => false;
        public string Identity(Selectable s) => null;
    }
}
