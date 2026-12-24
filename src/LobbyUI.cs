using System;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Models;

namespace SpireMate;

internal static partial class LobbyUI
{
    static void ClearBar(Control screen)
    {
        var old = screen.GetNodeOrNull<Control>("SpireMateBar");
        if (old != null) { screen.RemoveChild(old); old.QueueFree(); }
    }

    static HBoxContainer Bar(Control screen)
    {
        ClearBar(screen);
        var bar = new HBoxContainer { Name = "SpireMateBar", Alignment = BoxContainer.AlignmentMode.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 0 };
        screen.AddChild(bar);
        bar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
        bar.OffsetTop = 26;
        bar.OffsetBottom = 80;
        bar.AddThemeConstantOverride("separation", 10);
        var timer = new Timer { WaitTime = 0.12, Autostart = true }.Into(bar);
        void Align() => bar.Visible = MegaCrit.Sts2.Core.Nodes.CommonUi.NModalContainer.Instance?.OpenModal == null &&
            (screen is not NMainMenu main || !main.SubmenuStack.SubmenusOpen &&
             main.GetNode<Control>("MainMenuTextButtons").Visible);
        timer.Timeout += Align;
        Align();
        return bar;
    }

    [HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
    private static class MainSettings
    {
        static void Postfix(NMainMenu __instance)
        {
            var bar = Bar(__instance);
            SettingsWindow.Launch(__instance, bar, () => !__instance.SubmenuStack.SubmenusOpen);
        }
    }

    [HarmonyPatch(typeof(NMultiplayerSubmenu), "UpdateButtons")]
    internal static class LocalMenu
    {
        static void Postfix(NMultiplayerSubmenu __instance)
        {
            var bar = Bar(__instance);
            var start = Ui.Button("", () => Lobby.OpenLocal(__instance));
            start.Name = "LocalCoop";
            bar.AddChild(start);
            start.Disabled = SaveManager.Instance.HasMultiplayerRunSave;
            void Update()
            {
                start.Text = Locale.T("menu.local");
                start.TooltipText = Locale.T(start.Disabled ? "menu.finish" : "menu.offline");
            }
            Update();
            SettingsWindow.Launch(__instance, bar, () => true, Update);
            bar.VisibilityChanged += () => { if (bar.IsVisibleInTree()) Update(); };
        }
    }

    [HarmonyPatch(typeof(NCharacterSelectScreen), nameof(NCharacterSelectScreen.OnSubmenuOpened))]
    internal static class HostMenu
    {
        static void Postfix(NCharacterSelectScreen __instance)
        {
            var lobby = __instance.Lobby;
            if (lobby?.NetService.Type != NetGameType.Host || lobby.GameMode != MegaCrit.Sts2.Core.Runs.GameMode.Standard) { ClearBar(__instance); return; }
            var bar = Bar(__instance);
            var roles = ModelDb.AllCharacters
                .Where(Lobby.Supports)
                .OrderBy(c => c.Id.Entry == "IRONCLAD" ? 0 : c.Id.Entry == "SILENT" ? 1 : 2).ToArray();
            if (roles.Length == 0) return;
            Build(__instance, lobby, roles, bar);
        }
    }
}
