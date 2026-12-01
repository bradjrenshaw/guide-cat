using System;
using System.Collections.Generic;
using EK.UI.MenuSystem;
using GuideCat.UI.Graph;
using UnityEngine.UI;

namespace GuideCat.Screens
{
    /// <summary>
    /// Menu-specific knowledge layered on the generic <see cref="MenuScreen"/>: a menu whose meaning lives in
    /// game data rather than on-screen text (card art, icons, numbers beside icons) gets an adapter. The
    /// generic layer still finds, orders and operates the controls; an adapter only says what they are.
    /// </summary>
    public interface IMenuAdapter
    {
        bool Handles(Menu menu);

        /// <summary>Drop or add controls, and give some of them their own readout/behaviour (keyed by the
        /// Selectable's pointer). Runs before ordering, so added controls are placed by layout.</summary>
        void Adjust(Menu menu, List<Selectable> controls, Dictionary<IntPtr, NodeVtable> overrides);

        /// <summary>The menu's read-only text as composed lines (replacing the raw text scan), or null to
        /// keep the generic scan. Also what a popup reads on opening.</summary>
        IList<Func<string>> TextLines(Menu menu);

        /// <summary>Where focus should land when the menu opens, or null for the generic choice.</summary>
        Selectable Start(Menu menu, List<Selectable> controls);

        /// <summary>Handle Escape before the menu's own back (close an inner panel first). True = handled.</summary>
        bool Back(Menu menu);

        /// <summary>A stable identity for a control that should keep focus when the game swaps it for another
        /// (a lobby seat's "Add AI" becomes the new player's avatar button), or null for the default.</summary>
        string Identity(Selectable s);

        /// <summary>Controls that belong together as one labelled row (a lobby seat's "Customize" and
        /// "Remove", under "Bill (AI)"), or null to place the control by layout alone. Asked after
        /// <see cref="Adjust"/>; the row sits where its first control falls in layout order.</summary>
        RowGroup GroupOf(Selectable s) => null;

        /// <summary>Text the adapter already speaks elsewhere (a seat's player name, now its row's label),
        /// kept out of the text stop.</summary>
        bool HidesText(TMPro.TMP_Text t) => false;

        /// <summary>Read every control as one vertical list in layout order (no side-by-side rows).</summary>
        bool Vertical(Menu menu) => false;

        /// <summary>Put Back / Close at the end of the list instead of where the layout has it (top left).</summary>
        bool BackLast(Menu menu) => false;

        /// <summary>The menu's spoken name, when its heading isn't the topmost title text (a page whose first
        /// section title sits above its own heading), or null for the generic choice.</summary>
        string Name(Menu menu) => null;

        /// <summary>Every frame while the menu is showing: speak what changes on its own (a countdown).</summary>
        void Tick(Menu menu) { }
    }

    public sealed class RowGroup
    {
        public string Key;
        public Func<string> Label;
        /// <summary>This control's place within its row (lower first; layout order breaks ties).</summary>
        public int Order;

        public RowGroup At(int order) => new RowGroup { Key = Key, Label = Label, Order = order };
    }

    public static class MenuAdapters
    {
        public static readonly List<IMenuAdapter> All = new List<IMenuAdapter>
        {
            new DeckInfoAdapter(),
            new LobbyAdapter(),
            new TitleScreenAdapter(),
            new MainMenuAdapter(),
            new GameModeSelectAdapter(),
            new InviteSelectTypeAdapter(),
            new InviteFriendsAdapter(),
            new ShopLearnMoreAdapter(),
        };

        public static IMenuAdapter For(Menu menu)
        {
            foreach (var a in All)
            {
                try { if (a.Handles(menu)) return a; }
                catch (Exception e) { Main.Log?.Warning("[menus] adapter check: " + e.Message); }
            }
            return null;
        }
    }
}
