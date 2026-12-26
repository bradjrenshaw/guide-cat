using GuideCat.UI.Graph;

namespace GuideCat.UI
{
    /// <summary>
    /// The control-type registry: each entry is a <see cref="ControlType"/> VALUE — its settings key, the
    /// speak order of its announcement kinds, and the parts common to every control of the type (the
    /// localized role word). This replaces the legacy per-class identity ([AnnouncementOrder] attributes +
    /// [ElementSettingsKey] collapsing): a node factory just sets the type and gets the role word, the
    /// ordering, and the user's per-type announcement settings for free. Keys deliberately match the
    /// legacy collapsed keys where the concept already existed ("toggle", "slider"), so both systems share
    /// one settings identity during the migration.
    /// </summary>
    public static class ControlTypes
    {
        private static readonly string[] StandardOrder =
        {
            AnnouncementKinds.Label,
            AnnouncementKinds.Role,
            AnnouncementKinds.Value,
            AnnouncementKinds.Selected,
            AnnouncementKinds.Enabled,
            AnnouncementKinds.Tooltip,
            AnnouncementKinds.Position,
        };

        private static NodeAnnouncement[] RoleWord(string word)
            => new[] { new NodeAnnouncement(() => Loc.T("role." + word), kind: AnnouncementKinds.Role) };

        public static readonly ControlType Button = new ControlType
        {
            Key = "button",
            Order = StandardOrder,
            Common = () => RoleWord("button"),
        };

        public static readonly ControlType Toggle = new ControlType
        {
            Key = "toggle",
            Order = StandardOrder,
            Common = () => RoleWord("toggle"),
        };

        public static readonly ControlType Slider = new ControlType
        {
            Key = "slider",
            Order = StandardOrder,
            Common = () => RoleWord("slider"),
        };

        /// <summary>One option of a single-select group (dropdown options, tab rows). Key matches the
        /// legacy collapsed element key ("radio_button" — ProxySelectionItem + ProxyChoiceOption shared
        /// it), so existing user overrides keep applying. The role word's loc key has the legacy space:
        /// "role.radio button".</summary>
        public static readonly ControlType RadioButton = new ControlType
        {
            Key = "radio_button",
            Order = StandardOrder,
            Common = () => RoleWord("radio button"),
        };

        /// <summary>A dropdown (the game's term is combo box): value = the current option; activation
        /// opens the option submenu. Key matches the legacy collapsed element key.</summary>
        public static readonly ControlType ComboBox = new ControlType
        {
            Key = "combo_box",
            Order = StandardOrder,
            Common = () => RoleWord("combo box"),
        };

        /// <summary>A tab in a tab strip (settings pages, service-window pages).</summary>
        public static readonly ControlType Tab = new ControlType
        {
            Key = "tab",
            Order = StandardOrder,
            Common = () => RoleWord("tab"),
        };

        /// <summary>One binding slot of a key-binding row (label + current combo; rebind/clear). Key
        /// matches the legacy collapsed element key.</summary>
        public static readonly ControlType KeyBinding = new ControlType
        {
            Key = "key_binding",
            Order = StandardOrder,
            Common = () => RoleWord("key binding"),
        };

        /// <summary>A spell (known list, memorize slots): "label, spell[, state]".</summary>
        public static readonly ControlType Spell = new ControlType
        {
            Key = "spell",
            Order = StandardOrder,
            Common = () => RoleWord("spell"),
        };

        /// <summary>An inventory/loot/vendor item ("label, item[, state]").</summary>
        public static readonly ControlType Item = new ControlType
        {
            Key = "item",
            Order = StandardOrder,
            Common = () => RoleWord("item"),
        };

        /// <summary>An expandable group header (a tree section). No role word of its own — the announcer
        /// appends the expanded/collapsed state word.</summary>
        public static readonly ControlType Group = new ControlType
        {
            Key = "group",
            Order = StandardOrder,
        };

        /// <summary>A read-only text line — no role word; typed so its parts are still user-configurable.</summary>
        public static readonly ControlType Text = new ControlType
        {
            Key = "text",
            Order = StandardOrder,
        };

        /// <summary>A value picked from a list with previous/next arrows (language, difficulty): left/right
        /// change it, value = the shown option. Spoken as "slider", the usual word for a left/right value.</summary>
        public static readonly ControlType Selector = new ControlType
        {
            Key = "selector",
            Order = StandardOrder,
            Common = () => RoleWord("selector"),
        };

        /// <summary>One of several pictures shown in turn (the main menu's shop highlights): left/right turn
        /// to another, label = the one on show.</summary>
        public static readonly ControlType Carousel = new ControlType
        {
            Key = "carousel",
            Order = StandardOrder,
            Common = () => RoleWord("carousel"),
        };

        /// <summary>A game card (deck lists, the hand): label = the card's name.</summary>
        public static readonly ControlType Card = new ControlType
        {
            Key = "card",
            Order = StandardOrder,
            Common = () => RoleWord("card"),
        };

        /// <summary>A text input field: value = its current text.</summary>
        public static readonly ControlType Edit = new ControlType
        {
            Key = "edit",
            Order = StandardOrder,
            Common = () => RoleWord("edit"),
        };

        /// <summary>Every registered type, for settings registration. New types are added here.</summary>
        public static readonly ControlType[] All = { Button, Toggle, Slider, RadioButton, ComboBox, Tab, KeyBinding, Item, Spell, Group, Text, Edit, Selector, Carousel, Card };
    }
}
