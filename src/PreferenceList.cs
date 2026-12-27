using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace SpireMate;

// Both lists use the same paging and confirmed reset, but have separate
// catalogs, filters, edit counts and storage.
internal abstract class PreferenceList
{
    private const int PageSize = 7, All = 0, Edited = 1;
    protected sealed record Item(string Id, string Title, int Group);
    protected readonly VoteSettings settings = VoteSettings.Local;
    private readonly string name, keys;
    private readonly Item[] catalog;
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

    protected abstract int Adjusted { get; }
    protected abstract bool IsEdited(Item item);
    protected abstract void Reset();
    protected abstract void Controls(HBoxContainer row, Item item);

    protected PreferenceList(Node parent, Func<bool> editable, Action changed, string name, string keys,
        Func<OptionButton, IEnumerable<Item>> catalogFor)
    {
        this.name = name;
        this.keys = keys;
        this.editable = editable;
        this.changed = changed;
        Root = Ui.Column(parent, 12);
        Root.Name = name + "Preferences";
        SettingsWindow.Wrap(Root, Locale.T(keys + ".help"), 17, Ui.Muted);
        var toolbar = Ui.Row(Root, 12);
        group = SettingsWindow.Picker(toolbar, name + "Group");
        group.AddItem(Locale.T(keys + ".all"));
        group.AddItem(Locale.T("cards.edited"));
        catalog = catalogFor(group).OrderBy(item => item.Group).ThenBy(item => item.Title).ThenBy(item => item.Id).ToArray();

        search = Input(toolbar, name + "Search", 48);
        search.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        search.ClearButtonEnabled = true;
        search.PlaceholderText = Locale.T(keys + ".search");
        summary = Ui.Text(toolbar, "", 16, Ui.Teal);
        rows = Ui.Column(Root, 6);
        rows.Name = name + "Rows";
        rows.CustomMinimumSize = new(0, PageSize * 54 - 6);
        var footer = Ui.Row(Root, 12);
        reset = ActionButton(footer, "", name == "MateCard" ? "MateResetAll" : name + "ResetAll", Clear);
        reset.TooltipText = Locale.T(keys + ".resetHelp");
        pages = Ui.Text(footer, "", 17, Ui.White, true);
        pages.Name = name + "Page";
        pages.HorizontalAlignment = HorizontalAlignment.Center;
        back = ActionButton(footer, Locale.T("cards.prev"), name + "Prev", () => Render(page - 1));
        next = ActionButton(footer, Locale.T("cards.next"), name + "Next", () => Render(page + 1));
        search.TextChanged += _ => Render(0);
        group.ItemSelected += _ => Render(0);
        group.Select(All);
    }

    protected static LineEdit Input(Node parent, string name, int length)
    {
        var input = new LineEdit { Name = name, MaxLength = length, CustomMinimumSize = new(72, 42) }.Into(parent);
        Ui.Type(input, 17);
        input.AddThemeColorOverride("font_placeholder_color", new Color(Ui.Muted));
        input.AddThemeColorOverride("caret_color", new Color(Ui.Teal));
        input.AddThemeStyleboxOverride("normal", Ui.Surface("0C1721", Ui.Edge, 9, 6));
        input.AddThemeStyleboxOverride("focus", Ui.Surface("12212D", Ui.Teal, 9, 6));
        return input;
    }

    protected static Button ActionButton(Node parent, string text, string name, Action click)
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
        reset.Disabled = Adjusted == 0;
        reset.Text = Locale.T("cards.resetAll");
        reset.AddThemeColorOverride("font_color", new Color(Ui.Gold));
        summary.Text = Locale.T(keys + ".count", Adjusted);
    }

    private void Clear()
    {
        if (!editable() || !Root.Visible || Adjusted == 0) return;
        if (!confirm)
        {
            confirm = true;
            reset.Text = Locale.T(keys + ".confirm", Adjusted);
            reset.AddThemeColorOverride("font_color", new Color(Ui.Ember));
            return;
        }
        Reset();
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
            Edited => IsEdited(item),
            _ => group.Selected == item.Group
        }) && (term.Length == 0 || item.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
            || item.Id.Contains(term, StringComparison.OrdinalIgnoreCase));
        var matches = catalog.Where(Matches).ToArray();
        int count = Math.Max(1, (matches.Length + PageSize - 1) / PageSize);
        page = Math.Clamp(requested, 0, count - 1);
        pages.Text = Locale.T(keys + ".page", matches.Length, page + 1, count);
        next.Disabled = page + 1 >= count;
        back.Disabled = page == 0;
        Ui.Empty(rows);
        if (matches.Length == 0)
        {
            var empty = Ui.Text(rows, Locale.T(group.Selected == Edited && term.Length == 0 ?
                keys + ".noEdits" : keys + ".empty"), 19, Ui.Muted);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        }
        foreach (var item in matches.Skip(page * PageSize).Take(PageSize)) AddRow(item);
    }

    private void AddRow(Item item)
    {
        var row = Ui.Row(rows, 10);
        row.Name = name + "_" + item.Id;
        row.CustomMinimumSize = new(0, 48);
        var names = Ui.Column(row, 0);
        names.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        names.SizeFlagsStretchRatio = 1.2f;
        names.MouseFilter = Control.MouseFilterEnum.Pass;
        names.TooltipText = item.Title + "\n" + item.Id;
        Ui.Text(names, item.Title, 18, Ui.White, true);
        Ui.Text(names, group.GetItemText(item.Group), 14, Ui.Muted, true);
        Controls(row, item);
    }

    protected bool CanEdit(Control row) => editable() && row.IsVisibleInTree();

    protected void EditedItem(Item item)
    {
        Count();
        changed();
        if (group.Selected == Edited && !IsEdited(item))
            Callable.From(() =>
            {
                if (GodotObject.IsInstanceValid(Root) && Root.IsVisibleInTree() && group.Selected == Edited)
                    Render(page);
            }).CallDeferred();
    }
}
