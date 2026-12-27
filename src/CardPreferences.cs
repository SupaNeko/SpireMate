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
internal sealed class CardPreferences(Node parent, Func<bool> editable, Action changed)
    : PreferenceList(parent, editable, changed, "MateCard", "cards", Catalog)
{
    private const int Multiplayer = 2, Shared = 3;

    protected override int Adjusted => settings.AdjustedCards;
    protected override bool IsEdited(Item item) => settings.Offset(item.Id) != 0;
    protected override void Reset() => settings.ClearOffsets();

    private static IEnumerable<Item> Catalog(OptionButton group)
    {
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
        return ModelDb.AllCards.Where(card => !retired.Contains(card.Id))
            .DistinctBy(card => card.Id.Entry)
            .Select(card => new Item(card.Id.Entry, Caption.Title(card),
                card.MultiplayerConstraint == CardMultiplayerConstraint.MultiplayerOnly ? Multiplayer :
                byRole.GetValueOrDefault(card.Id.Entry, Shared)));
    }

    protected override void Controls(HBoxContainer row, Item item)
    {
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
            if (!CanEdit(row)) return;
            settings.SetOffset(item.Id, number);
            Display(settings.Offset(item.Id));
            EditedItem(item);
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
