using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Runs;

namespace SpireMate;

internal static partial class LobbyUI
{
    [HarmonyPatch(typeof(NMultiplayerLoadGameScreen), nameof(NMultiplayerLoadGameScreen.OnSubmenuOpened))]
    private static class ResumeVotes
    {
        static void Postfix(NMultiplayerLoadGameScreen __instance)
        {
            var lobby = __instance._runLobby;
            if (lobby?.NetService is not NetHostGameService host || lobby.GameMode != GameMode.Standard ||
                !lobby.Run.Players.Any(p => Lobby.IsBot(p.NetId)))
            {
                ClearBar(__instance);
                return;
            }
            bool CanEdit() => __instance._runLobby == lobby && host.IsConnected && !lobby._isBeginningRun &&
                lobby.Players.Any(p => p.id == host.NetId && !p.isReady);
            var bar = Bar(__instance);
            var row = Ui.Row(Ui.Panel(bar, "101B26F7", "8B7855", 12, 9), 12);
            var model = Ui.Text(row, Locale.T("model.resume") + ModelTitle(Journal.Model), 18, Ui.Teal);
            model.Name = "MateLockedModel";
            var lockSettings = SettingsWindow.Launch(__instance, row, CanEdit,
                () => model.Text = Locale.T("model.resume") + ModelTitle(Journal.Model));
            var timer = new Timer { WaitTime = 0.2, Autostart = true }.Into(bar);
            timer.Timeout += () => lockSettings(!CanEdit());
        }
    }
}
