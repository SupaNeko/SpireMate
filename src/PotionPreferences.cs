using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.PotionPools;

namespace SpireMate;

internal sealed class PotionPreferences(Node parent, Func<bool> editable, Action changed)
    : PreferenceList(parent, editable, changed, "MatePotion", "potions", Catalog)
{
    protected override int Adjusted => settings.AdjustedPotions;
    protected override bool IsEdited(Item item) => settings.PotionFor(item.Id) != PotionRule.Auto;
    protected override void Reset() => settings.ClearPotions();

    private static IEnumerable<Item> Catalog(OptionButton group)
    {
        int events = group.ItemCount;
        group.AddItem(Locale.T("potions.event"));
        int combat = group.ItemCount;
        group.AddItem(Locale.T("potions.combat"));
        int other = group.ItemCount;
        group.AddItem(Locale.T("potions.other"));
        int automatic = group.ItemCount;
        group.AddItem(Locale.T("potions.passive"));

        var excluded = ModelDb.PotionPool<DeprecatedPotionPool>().AllPotions
            .Concat(ModelDb.PotionPool<MockPotionPool>().AllPotions).Select(p => p.Id).ToHashSet();
        return ModelDb.AllPotions.Concat(ModelDb.AllCharacters.SelectMany(c => c.StartingPotions))
            .Where(p => !excluded.Contains(p.Id)).DistinctBy(p => p.Id.Entry)
            .Select(p => new Item(p.Id.Entry, Caption.Title(p),
                p.Usage == PotionUsage.Automatic ? automatic : p.Rarity == PotionRarity.Event ? events :
                p.Usage == PotionUsage.CombatOnly ? combat : other));
    }

    protected override void Controls(HBoxContainer row, Item item)
    {
        var options = new (PotionRule Rule, string Label, Button Button)[3];
        void Display()
        {
            var selected = settings.PotionFor(item.Id);
            foreach (var (rule, label, button) in options)
            {
                bool active = selected == rule;
                button.Text = active ? "✓ " + label : label;
                Ui.Style(button, active, 16);
                button.FocusMode = Control.FocusModeEnum.All;
                if (active && rule == PotionRule.Reject)
                {
                    button.AddThemeStyleboxOverride("normal", Ui.Surface("452C32", Ui.Ember, 15, 7));
                    Ui.Type(button, 16, Ui.Ember);
                }
            }
        }
        void Add(PotionRule rule, string key)
        {
            var button = ActionButton(row, "", "MatePotion" + rule, () =>
            {
                if (!CanEdit(row)) return;
                settings.SetPotion(item.Id, rule);
                Display();
                EditedItem(item);
            });
            button.CustomMinimumSize = new(rule == PotionRule.Auto ? 135 : 186, 42);
            button.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            options[(int)rule] = (rule, Locale.T(key), button);
        }
        Add(PotionRule.Auto, "potions.auto");
        Add(PotionRule.Keep, "potions.keep");
        Add(PotionRule.Reject, "potions.reject");
        Display();
    }
}
