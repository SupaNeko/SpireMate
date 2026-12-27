using System;
using Godot;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

namespace SpireMate;

// The settings belong to this host, not a save or a particular AI seat.
// Keep one window per visible menu, outside the roster layout and its scroll.
internal sealed class SettingsWindow
{
    private readonly VoteSettings settings = VoteSettings.Local;
    private readonly Func<bool> canEdit;
    private readonly Control shade;
    private readonly PanelContainer panel;
    private readonly VBoxContainer general;
    private readonly Label title, saved;
    private readonly Button close, generalTab, cardTab, potionTab;
    private readonly ScrollContainer scroll;
    private readonly VBoxContainer body;
    private readonly Action languageChanged;
    private readonly Action refreshLanguage;
    private readonly OptionButton route, events, relics, unknown;
    private readonly Label unknownTitle, unknownHelp;
    private readonly Label routeTitle, eventTitle, relicTitle, routeHelp, eventHelp, relicHelp;
    private CardPreferences? cards;
    private PotionPreferences? potions;
    private string language = "";

    internal static Action<bool> Launch(Control screen, Control row, Func<bool> canEdit, Action? translated = null)
    {
        SettingsWindow? window = null;
        Button launch = null!;
        void Translate()
        {
            launch.Text = Locale.T("settings.title");
            translated?.Invoke();
        }
        void Open()
        {
            if (!canEdit() || !launch.IsVisibleInTree() || NModalContainer.Instance?.OpenModal != null) return;
            window ??= new SettingsWindow(screen, canEdit, Translate);
            window.OpenGeneral();
        }
        launch = Ui.Button(Locale.T("settings.title"), Open, 18).Into(row);
        launch.Name = "MateSettings";
        launch.VisibilityChanged += () =>
        {
            if (!launch.IsVisibleInTree()) window?.Close();
            else launch.Text = Locale.T("settings.title");
        };
        launch.TreeExiting += () =>
        {
            if (window == null || !GodotObject.IsInstanceValid(window.shade)) return;
            window.Close();
            window.shade.QueueFree();
        };
        return locked =>
        {
            launch.Disabled = locked;
            if (locked) window?.Close();
        };
    }

    private SettingsWindow(Control screen, Func<bool> canEdit, Action translated)
    {
        this.canEdit = canEdit;
        languageChanged = translated;
        shade = new ColorRect
        {
            Name = "MateSettingsOverlay", Color = new Color("050A12A8"), Visible = false, ZIndex = 50,
            MouseFilter = Control.MouseFilterEnum.Stop, MouseForcePassScrollEvents = false
        }.Into(screen);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        shade.GuiInput += input =>
        {
            if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                shade.AcceptEvent();
                Close();
            }
        };
        panel = Ui.Panel(shade, Ui.Ink, "907B56", 24, 18);
        panel.Name = "MateSettingsPanel";
        panel.MouseFilter = Control.MouseFilterEnum.Stop;
        panel.MouseForcePassScrollEvents = false;
        panel.GuiInput += input =>
        {
            if (input is InputEventKey { Keycode: Key.Escape, Pressed: true })
            {
                panel.AcceptEvent();
                Close();
            }
        };
        var sheet = Ui.Column(panel, 14);
        var header = Ui.Row(sheet, 12);
        title = Ui.Text(header, "", 26, Ui.Gold, true);
        close = Ui.Button("", Close, 17).Into(header);
        close.Name = "MateSettingsClose";
        close.Shortcut = new Shortcut { Events = [new InputEventKey { Keycode = Key.Escape }] };
        var tabs = Ui.Row(sheet, 10);
        generalTab = Ui.Button("", OpenGeneral, 18).Into(tabs);
        generalTab.Name = "MateSettingsGeneral";
        cardTab = Ui.Button("", OpenCards, 18).Into(tabs);
        cardTab.Name = "MateSettingsCards";
        potionTab = Ui.Button("", OpenPotions, 18).Into(tabs);
        potionTab.Name = "MateSettingsPotions";
        saved = Ui.Text(tabs, "", 16, Ui.Muted, true);
        saved.Name = "MateSettingsSave";
        saved.MouseFilter = Control.MouseFilterEnum.Pass;
        saved.HorizontalAlignment = HorizontalAlignment.Right;
        scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            MouseForcePassScrollEvents = false, FollowFocus = true
        }.Into(sheet);
        body = Ui.Column(scroll);
        body.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        general = Ui.Column(body, 20);

        (Label, OptionButton, Label) Preference(string name)
        {
            var row = Ui.Row(general, 20);
            var copy = Ui.Column(row, 4);
            copy.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var caption = Ui.Text(copy, "", 20);
            var help = Wrap(copy, "", 17, Ui.Muted);
            var picker = Picker(row, name);
            picker.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            return (caption, picker, help);
        }
        (routeTitle, route, routeHelp) = Preference("MateRouteMode");
        (eventTitle, events, eventHelp) = Preference("MateSharedEventMode");
        (relicTitle, relics, relicHelp) = Preference("MateContestRelics");
        (unknownTitle, unknown, unknownHelp) = Preference("MateUnknownCards");
        route.ItemSelected += index =>
        {
            if (index is 0 or 1 && Editable()) settings.SelectRoute((VoteMode)index);
            UpdateValues();
        };
        events.ItemSelected += index =>
        {
            if (index is >= 0 and <= 2 && Editable()) settings.SelectSharedEvent(index == 0 ? null : (VoteMode)(index - 1));
            UpdateValues();
        };
        relics.ItemSelected += index =>
        {
            if (index is 0 or 1 && Editable()) settings.SelectContestRelics(index == 0);
            UpdateValues();
        };
        unknown.ItemSelected += index =>
        {
            if (index is 0 or 1 && Editable()) settings.SelectHostPicksUnknown(index == 1);
            UpdateValues();
        };
        refreshLanguage = Ui.LanguagePicker(general, "MateMenuLanguage", Translate);
        shade.Resized += Resize;
    }

    internal static Label Wrap(Node parent, string text, int size, string color)
    {
        var label = Ui.Text(parent, text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    internal static OptionButton Picker(Node parent, string name)
    {
        var picker = new OptionButton { Name = name, CustomMinimumSize = new(218, 44) }.Into(parent);
        Ui.Style(picker, size: 18);
        picker.FocusMode = Control.FocusModeEnum.All;
        picker.GetPopup().AddThemeFontOverride("font", Ui.Font);
        picker.GetPopup().AddThemeFontSizeOverride("font_size", 18);
        return picker;
    }

    private void Translate()
    {
        title.Text = Locale.T("settings.title");
        generalTab.Text = Locale.T("settings.general");
        cardTab.Text = Locale.T("settings.cards");
        potionTab.Text = Locale.T("settings.potions");
        close.Text = Locale.T("settings.close");
        routeTitle.Text = Locale.T("vote.route");
        eventTitle.Text = Locale.T("vote.events");
        relicTitle.Text = Locale.T("settings.contest");
        unknownTitle.Text = Locale.T("settings.unknown");
        unknown.Clear();
        unknown.AddItem(Locale.T("settings.unknownAuto"));
        unknown.AddItem(Locale.T("settings.unknownHost"));
        route.Clear();
        events.Clear();
        relics.Clear();
        route.AddItem(Locale.T("vote.follow"));
        route.AddItem(Locale.T("vote.independent"));
        events.AddItem(Locale.T("vote.inherit"));
        events.AddItem(Locale.T("vote.follow"));
        events.AddItem(Locale.T("vote.independent"));
        relics.AddItem(Locale.T("settings.contestOn"));
        relics.AddItem(Locale.T("settings.contestOff"));
        UpdateValues();
        if (language == Locale.Language) return;
        if (cards != null)
        {
            body.RemoveChild(cards.Root);
            cards.Root.QueueFree();
            cards = null;
        }
        if (potions != null)
        {
            body.RemoveChild(potions.Root);
            potions.Root.QueueFree();
            potions = null;
        }
        if (language.Length > 0) languageChanged();
        language = Locale.Language;
    }

    private void UpdateValues()
    {
        route.Select((int)settings.RouteMode);
        events.Select(settings.SharedEventOverride is { } mode ? 1 + (int)mode : 0);
        relics.Select(settings.ContestRelics ? 0 : 1);
        unknown.Select(settings.HostPicksUnknown ? 1 : 0);
        unknownHelp.Text = Locale.T(settings.HostPicksUnknown ? "settings.unknownWait" : "settings.unknownDefault");
        routeHelp.Text = Locale.T(settings.RouteMode == VoteMode.Independent ? "vote.routeSolo" : "vote.routeFollow");
        eventHelp.Text = Locale.T(settings.SharedEventMode == VoteMode.Independent ? "vote.eventSolo" : "vote.eventFollow");
        relicHelp.Text = Locale.T(settings.ContestRelics ? "settings.contestHelp" : "settings.yieldHelp");
        Status();
    }

    private void Status()
    {
        Ui.Type(saved, 16, settings.Problem == null ? Ui.Muted : Ui.Ember);
        saved.Text = Locale.T(settings.Problem == null ? "settings.saved" : "settings.unsaved").Trim();
        saved.TooltipText = settings.Problem == null ? saved.Text : saved.Text + "\n" + settings.Problem;
    }

    private bool Editable() => shade.IsVisibleInTree() && canEdit() && NModalContainer.Instance?.OpenModal == null;

    private void OpenGeneral()
    {
        if (!canEdit()) return;
        CommitInput();
        shade.Visible = true;
        refreshLanguage();
        UpdateValues();
        Switch(generalTab);
    }

    private void OpenCards()
    {
        if (!Editable()) return;
        cards ??= new CardPreferences(body, Editable, Status);
        Switch(cardTab, cards);
    }

    private void OpenPotions()
    {
        if (!Editable()) return;
        CommitInput();
        potions ??= new PotionPreferences(body, Editable, Status);
        Switch(potionTab, potions);
    }

    private void Switch(Button active, PreferenceList? list = null)
    {
        general.Visible = active == generalTab;
        if (cards != null) cards.Root.Visible = active == cardTab;
        if (potions != null) potions.Root.Visible = active == potionTab;
        list?.Open();
        Ui.Style(generalTab, active == generalTab, 18);
        Ui.Style(cardTab, active == cardTab, 18);
        Ui.Style(potionTab, active == potionTab, 18);
        generalTab.FocusMode = cardTab.FocusMode = potionTab.FocusMode = close.FocusMode = Control.FocusModeEnum.All;
        scroll.ScrollVertical = 0;
        Resize();
        active.GrabFocus();
    }

    private void Resize()
    {
        if (!shade.Visible || shade.Size.X <= 0 || shade.Size.Y <= 0) return;
        var bounds = shade.Size - new Vector2(40, 40);
        panel.Size = bounds.Min(general.Visible ? new Vector2(854, 592) : new Vector2(944, 718));
        panel.Position = ((shade.Size - panel.Size) * 0.5f).Round();
    }

    private void Close()
    {
        if (!shade.Visible) return;
        CommitInput();
        shade.Visible = false;
    }

    private void CommitInput()
    {
        if (shade.IsInsideTree() && shade.GetViewport().GuiGetFocusOwner() is LineEdit input &&
            shade.IsAncestorOf(input)) input.ReleaseFocus();
    }
}
