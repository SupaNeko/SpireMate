using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;

namespace SpireMate;

// Build from the active game's model database only when the card tab is opened.
// A save uses stable card IDs; titles and groups are display data, never keys.
internal sealed class CardPreferences
{
    private const int PageSize = 7;
    private const int All = 0, Edited = 1, Multiplayer = 2, Shared = 3;
    private sealed record Item(string Id, string Title, int Group);
    private readonly Item[] catalog;
    private readonly VoteSettings settings = VoteSettings.Local;
    private readonly Func<bool> editable;
    private readonly Action changed;
    internal readonly VBoxContainer Root;
    private readonly VBoxContainer rows;
    private readonly OptionButton group;
    private readonly LineEdit search;
    private readonly Label summary, pages;
    private readonly Button reset, back, next;
    private bool confirm;
    private int page;

    internal CardPreferences(Node parent, Func<bool> editable, Action changed)
    {
        this.editable = editable;
        this.changed = changed;
        Root = Ui.Column(parent, 12);
        Root.Name = "MateCardPreferences";
        SettingsWindow.Wrap(Root, Locale.T("cards.help"), 17, Ui.Muted);
        var toolbar = Ui.Row(Root, 12);
        group = SettingsWindow.Picker(toolbar, "MateCardGroup");
        group.AddItem(Locale.T("cards.all"));
        group.AddItem(Locale.T("cards.edited"));
        group.AddItem(Locale.T("cards.multi"));
        group.AddItem(Locale.T("cards.shared"));

        var byRole = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var role in ModelDb.AllCharacters)
        {
            int index = group.ItemCount;
            group.AddItem(Caption.Title(role));
            foreach (var card in role.CardPool.AllCards.Concat(role.StartingDeck))
                byRole.TryAdd(card.Id.Entry, index);
        }
        var retired = ModelDb.CardPool<DeprecatedCardPool>().AllCardIds.ToHashSet();
        catalog = ModelDb.AllCards.Where(card => !retired.Contains(card.Id))
            .DistinctBy(card => card.Id.Entry)
            .Select(card => new Item(card.Id.Entry, Caption.Title(card),
                card.MultiplayerConstraint == CardMultiplayerConstraint.MultiplayerOnly ? Multiplayer :
                byRole.GetValueOrDefault(card.Id.Entry, Shared)))
            .OrderBy(item => item.Group).ThenBy(item => item.Title).ThenBy(item => item.Id).ToArray();

        search = Input(toolbar, "MateCardSearch", 48);
        search.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        search.ClearButtonEnabled = true;
        search.PlaceholderText = Locale.T("cards.search");
        summary = Ui.Text(toolbar, "", 16, Ui.Teal);
        rows = Ui.Column(Root, 6);
        rows.Name = "MateCardRows";
        rows.CustomMinimumSize = new(0, PageSize * 54 - 6);
        var footer = Ui.Row(Root, 12);
        reset = ActionButton(footer, "", "MateResetAll", Clear);
        reset.TooltipText = Locale.T("cards.resetHelp");
        pages = Ui.Text(footer, "", 17, Ui.White, true);
        pages.Name = "MateCardPage";
        pages.HorizontalAlignment = HorizontalAlignment.Center;
        back = ActionButton(footer, Locale.T("cards.prev"), "MateCardPrev", () => Render(page - 1));
        next = ActionButton(footer, Locale.T("cards.next"), "MateCardNext", () => Render(page + 1));
        search.TextChanged += _ => Render(0);
        group.ItemSelected += _ => Render(0);
        group.Select(All);
    }

    private static LineEdit Input(Node parent, string name, int length)
    {
        var input = new LineEdit { Name = name, MaxLength = length, CustomMinimumSize = new(72, 42) }.Into(parent);
        Ui.Type(input, 17);
        input.AddThemeColorOverride("font_placeholder_color", new Color(Ui.Muted));
        input.AddThemeColorOverride("caret_color", new Color(Ui.Teal));
        input.AddThemeStyleboxOverride("normal", Ui.Surface("0C1721", Ui.Edge, 9, 6));
        input.AddThemeStyleboxOverride("focus", Ui.Surface("12212D", Ui.Teal, 9, 6));
        return input;
    }

    private static Button ActionButton(Node parent, string text, string name, Action click)
    {
        var button = Ui.Button(text, click, 16).Into(parent);
        button.Name = name;
        button.FocusMode = Control.FocusModeEnum.All;
        return button;
    }

    internal void Open()
    {
        Root.Visible = true;
        Render(page);
    }

    private void Count()
    {
        confirm = false;
        reset.Disabled = settings.AdjustedCards == 0;
        reset.Text = Locale.T("cards.resetAll");
        reset.AddThemeColorOverride("font_color", new Color(Ui.Gold));
        summary.Text = Locale.T("cards.count", settings.AdjustedCards);
    }

    private void Clear()
    {
        if (!editable() || !Root.Visible || settings.AdjustedCards == 0) return;
        if (!confirm)
        {
            confirm = true;
            reset.Text = Locale.T("cards.confirm", settings.AdjustedCards);
            reset.AddThemeColorOverride("font_color", new Color(Ui.Ember));
            return;
        }
        settings.ClearOffsets();
        changed();
        Render(0);
    }

    private void Render(int requested)
    {
        Count();
        string term = search.Text.Trim();
        bool Matches(Item item) => (group.Selected switch
        {
            All => true,
            Edited => settings.Offset(item.Id) != 0,
            _ => group.Selected == item.Group
        }) && (term.Length == 0 || item.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
            || item.Id.Contains(term, StringComparison.OrdinalIgnoreCase));
        var matches = catalog.Where(Matches).ToArray();
        int count = Math.Max(1, (matches.Length + PageSize - 1) / PageSize);
        page = Math.Clamp(requested, 0, count - 1);
        pages.Text = Locale.T("cards.page", matches.Length, page + 1, count);
        next.Disabled = page + 1 >= count;
        back.Disabled = page == 0;
        Ui.Empty(rows);
        if (matches.Length == 0)
        {
            var empty = Ui.Text(rows, Locale.T(group.Selected == Edited && term.Length == 0 ?
                "cards.noEdits" : "cards.empty"), 19, Ui.Muted);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        }
        foreach (var item in matches.Skip(page * PageSize).Take(PageSize)) AddRow(item);
    }

    private void AddRow(Item item)
    {
        var row = Ui.Row(rows, 10);
        row.Name = "MateCard_" + item.Id;
        row.CustomMinimumSize = new(0, 48);
        var names = Ui.Column(row, 0);
        names.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        names.SizeFlagsStretchRatio = 1.2f;
        names.MouseFilter = Control.MouseFilterEnum.Pass;
        names.TooltipText = item.Title + "\n" + item.Id;
        Ui.Text(names, item.Title, 18, Ui.White, true);
        Ui.Text(names, group.GetItemText(item.Group), 14, Ui.Muted, true);
        Action<int> apply = null!;
        var veto = ActionButton(row, Locale.T("cards.never"), "MateVeto", () => apply(-100));
        var slider = new HSlider
        {
            Name = "MateWeight", MinValue = -100, MaxValue = 100, Step = 1, TickCount = 3,
            Scrollable = false, CustomMinimumSize = new(112, 42),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseDefaultCursorShape = Control.CursorShape.PointingHand
        }.Into(row);
        var force = ActionButton(row, Locale.T("cards.always"), "MateForce", () => apply(100));
        var value = Input(row, "MateOffset", 4);
        value.Alignment = HorizontalAlignment.Center;
        var restore = ActionButton(row, Locale.T("cards.reset"), "MateReset", () => apply(0));

        void Display(int number)
        {
            slider.SetValueNoSignal(number);
            value.Text = number.ToString("+0;-0;0", CultureInfo.InvariantCulture);
            Ui.Type(value, 17, number > 0 ? Ui.Teal : number < 0 ? Ui.Ember : Ui.White);
            restore.Disabled = number == 0;
            veto.AddThemeColorOverride("font_color", new Color(number == -100 ? Ui.Ember : Ui.Muted));
            force.AddThemeColorOverride("font_color", new Color(number == 100 ? Ui.Teal : Ui.Muted));
        }
        apply = number =>
        {
            if (!editable() || !row.IsVisibleInTree()) return;
            settings.SetOffset(item.Id, number);
            Display(settings.Offset(item.Id));
            Count();
            changed();
            if (group.Selected == Edited && number == 0)
                Callable.From(() =>
                {
                    if (GodotObject.IsInstanceValid(Root) && Root.IsVisibleInTree() && group.Selected == Edited)
                        Render(page);
                }).CallDeferred();
        };
        void Enter()
        {
            if (int.TryParse(value.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var offset))
                apply(Math.Clamp(offset, -100, 100));
            else Display(settings.Offset(item.Id));
        }
        bool dragging = false;
        slider.DragStarted += () => dragging = true;
        slider.ValueChanged += number =>
        {
            if (dragging) Display((int)number);
            else apply((int)number);
        };
        slider.DragEnded += _ => { dragging = false; apply((int)slider.Value); };
        value.FocusEntered += () => value.SelectAll();
        value.FocusExited += Enter;
        value.TextSubmitted += _ => value.ReleaseFocus();
        Display(settings.Offset(item.Id));
    }
}
