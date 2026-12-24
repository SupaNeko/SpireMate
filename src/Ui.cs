using System;
using Godot;

namespace SpireMate;

internal static class Ui
{
    internal const string Ink = "101A24", Slate = "1B2C3A", Edge = "405261", Muted = "A6BDCA",
        White = "F1F4EC", Gold = "F2D599", Teal = "83E0D1", Ember = "F0ABA0";

    private static readonly SystemFont font = new();
    private static string? fontLanguage;
    internal static Font Font
    {
        get
        {
            var language = Locale.Language;
            if (fontLanguage != language)
            {
                fontLanguage = language;
                font.FontNames = language == "ja"
                    ? ["Yu Gothic UI", "Meiryo UI", "Hiragino Sans", "Noto Sans JP", "Noto Sans CJK JP", "Microsoft YaHei UI"]
                    : ["Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI", "PingFang SC", "Noto Sans CJK SC", "Meiryo UI"];
            }
            return font;
        }
    }

    // This preference is per computer, including on a guest. Do not tie it to
    // lobby edit rights or use a network message to change the player's view.
    internal static Action LanguagePicker(Control parent, string name, Action refresh)
    {
        var row = Row(parent);
        var label = Text(row, "", 16, Muted);
        var picker = new OptionButton { Name = name, CustomMinimumSize = new(168, 40) }.Into(row);
        Style(picker, size: 16);
        picker.FocusMode = Control.FocusModeEnum.All;
        picker.GetPopup().AddThemeFontOverride("font", Font);
        picker.GetPopup().AddThemeFontSizeOverride("font_size", 17);
        var settings = VoteSettings.Local;
        foreach (var code in Locale.Choices) picker.AddItem(Locale.T("language." + code));
        string? shown = null;
        string? choice = null;
        void Update()
        {
            if (shown == Locale.Language && choice == settings.Language) return;
            shown = Locale.Language;
            choice = settings.Language;
            Type(label, 16, settings.Problem == null ? Muted : Ember);
            label.Text = Locale.T("language.title") + (settings.Problem == null ? "" : " *");
            picker.TooltipText = Locale.T("language.help") + (settings.Problem == null ? "" : Locale.T("settings.unsaved"));
            for (int i = 0; i < Locale.Choices.Length; i++)
                picker.SetItemText(i, Locale.T("language." + Locale.Choices[i]));
            picker.Select(Array.IndexOf(Locale.Choices, choice));
            refresh();
        }
        picker.ItemSelected += index =>
        {
            if ((ulong)index >= (ulong)Locale.Choices.Length) return;
            settings.SelectLanguage(Locale.Choices[index]);
            choice = null;
            Update();
        };
        Update();
        return Update;
    }

    internal static T Into<T>(this T child, Node parent) where T : Node
    {
        parent.AddChild(child);
        return child;
    }

    internal static void Empty(Node box)
    {
        foreach (var child in box.GetChildren()) { box.RemoveChild(child); child.QueueFree(); }
    }

    internal static StyleBoxFlat Surface(string color, string border = Edge, int h = 12, int v = 8, int radius = 8)
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color(color), BorderColor = new Color(border),
            ContentMarginLeft = h, ContentMarginRight = h, ContentMarginTop = v, ContentMarginBottom = v
        };
        style.SetCornerRadiusAll(radius);
        style.SetBorderWidthAll(1);
        return style;
    }

    internal static PanelContainer Panel(Node parent, string bg = Ink, string border = Edge, int h = 12, int v = 8)
    {
        var panel = new PanelContainer().Into(parent);
        panel.AddThemeStyleboxOverride("panel", Surface(bg, border, h, v, 12));
        return panel;
    }

    internal static HBoxContainer Row(Node parent, int gap = 8)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }.Into(parent);
        row.AddThemeConstantOverride("separation", gap);
        return row;
    }

    internal static VBoxContainer Column(Node parent, int gap = 8)
    {
        var col = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }.Into(parent);
        col.AddThemeConstantOverride("separation", gap);
        return col;
    }

    internal static void Type(Control control, int size, string fg = White)
    {
        control.AddThemeFontOverride("font", Font);
        control.AddThemeFontSizeOverride("font_size", size);
        control.AddThemeColorOverride("font_color", new Color(fg));
    }

    internal static Label Text(Node parent, string text, int size = 19, string color = White, bool flex = false)
    {
        var result = new Label
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, ClipText = flex,
            TextOverrunBehavior = flex ? TextServer.OverrunBehavior.TrimEllipsis : TextServer.OverrunBehavior.NoTrimming,
            SizeFlagsHorizontal = flex ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill
        }.Into(parent);
        Type(result, size, color);
        return result;
    }

    internal static void Style(Button button, bool active = false, int size = 19)
    {
        button.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        button.FocusMode = Control.FocusModeEnum.None;
        Type(button, size, active ? Teal : Gold);
        button.AddThemeStyleboxOverride("normal", Surface(active ? "1E4449" : Slate, active ? "529A95" : Edge, 15, 7));
        button.AddThemeStyleboxOverride("hover", Surface("284555", "C5AE7C", 15, 7));
        button.AddThemeStyleboxOverride("pressed", Surface("36585E", "79C3B3", 15, 7));
        button.AddThemeStyleboxOverride("disabled", Surface("17242E", "233746", 15, 7));
        button.AddThemeColorOverride("font_hover_color", new Color("FFF0CF"));
        button.AddThemeColorOverride("font_pressed_color", new Color("FFFFFF"));
        button.AddThemeColorOverride("font_disabled_color", new Color("80909B"));
    }

    internal static Button Button(string text, Action click, int size = 19, bool active = false)
    {
        var result = new Button { Text = text, CustomMinimumSize = new Vector2(0, 42) };
        Style(result, active, size);
        result.Pressed += () => { try { click(); } catch (Exception e) { Entry.Error(e); } };
        return result;
    }
}
