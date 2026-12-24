using System;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Runs;

namespace SpireMate;

internal sealed partial class Inspector
{
    private Control? pauseAnchor;
    private Player? pauseHost;
    private HostTurn? pauseMenu;
    private PanelContainer? pauseBubble;
    private Button? pauseChoice;
    private Label? pauseHint;
    private Polygon2D? pauseTail;
    private bool pauseIntent, pointerDown;

    // Subscribe to the existing character hitbox, never place an invisible
    // button over targeting, card dragging or the vanilla character tooltip.
    private void BindCharacter(Control? hitbox, Player? host)
    {
        if (pauseAnchor == hitbox && pauseHost == host) return;
        // A guest keeps the host's hitbox solely as a label anchor.
        if (pauseHost != null && GodotObject.IsInstanceValid(pauseAnchor)) pauseAnchor!.GuiInput -= CharacterClick;
        pauseMenu = null;
        pauseAnchor = hitbox;
        pauseHost = host;
        if (hitbox != null && host != null) hitbox.GuiInput += CharacterClick;
        if (pauseBubble != null) pauseBubble.Visible = false;
    }

    private bool CanOpenPause()
    {
        var room = NCombatRoom.Instance;
        if (room == null || pauseHost == null || !Team.CanControl(pauseHost) ||
            !root.Visible || !GodotObject.IsInstanceValid(pauseAnchor) || !pauseAnchor!.IsVisibleInTree() ||
            room.GetCreatureNode(pauseHost.Creature)?.Hitbox != pauseAnchor ||
            ActiveScreenContext.Instance.GetCurrentScreen() != room ||
            NPlayerHand.Instance is not { InCardPlay: false, IsInCardSelection: false }) return false;
        var targeting = NTargetManager.Instance;
        return !targeting.IsInSelection && targeting.LastTargetingFinishedFrame != root.GetTree().GetFrame();
    }

    private void CharacterClick(InputEvent input)
    {
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true, DoubleClick: false }) return;
        try
        {
            if (!CanOpenPause()) return;
            pauseMenu = pauseMenu != null ? null :
                HostTurn.Capture(pauseHost!, CombatManager.Instance, RunManager.Instance);
            pauseIntent = !Journal.PlayPaused;
            UpdatePause();
        }
        catch (Exception e) { Entry.Error(e); }
    }

    private void ConfirmPause()
    {
        if (pauseMenu is not { } turn || !CanOpenPause() || pauseChoice?.IsVisibleInTree() != true) return;
        pauseMenu = null;
        Team.SetPlayPaused(turn, pauseIntent);
        UpdatePause();
    }

    private void ReadPauseInput()
    {
        bool down = Input.IsMouseButtonPressed(MouseButton.Left);
        if (pauseMenu != null && (Input.IsKeyPressed(Key.Escape) || Input.IsMouseButtonPressed(MouseButton.Right) ||
            down && !pointerDown && pauseBubble != null && !pauseBubble.GetGlobalRect().HasPoint(root.GetGlobalMousePosition()) &&
            GodotObject.IsInstanceValid(pauseAnchor) && !pauseAnchor!.GetGlobalRect().HasPoint(pauseAnchor.GetGlobalMousePosition())))
        {
            pauseMenu = null;
            if (pauseBubble != null) pauseBubble.Visible = false;
        }
        pointerDown = down;
    }

    private void UpdatePause()
    {
        var cm = CombatManager.Instance;
        var rm = RunManager.Instance;
        var room = NCombatRoom.Instance;
        var net = rm.NetService;
        bool paused = Journal.PlayPaused;
        bool host = net is NetHostGameService;
        if (!cm.IsInProgress || room == null || cm.IsOverOrEnding || (!host && !paused))
        {
            BindCharacter(null, null);
            return;
        }
        ulong id = net is NetClientGameService guest ? guest.HostNetId : net.NetId;
        var player = run.Players.FirstOrDefault(p => p.NetId == id);
        var actor = player == null ? null : room.GetCreatureNode(player.Creature);
        var anchor = actor?.Hitbox;
        if (player == null || actor == null || anchor == null || !anchor.IsVisibleInTree())
        {
            BindCharacter(null, null);
            return;
        }
        BindCharacter(anchor, host ? player : null);
        bool available = host && actor.IsInteractable && CanOpenPause();
        if (!available || pauseMenu != null && (!pauseMenu.Current(cm, rm) || pauseIntent == paused))
            pauseMenu = null;
        bool hovering = available && root.GetViewport().GuiGetHoveredControl() == anchor;
        bool show = pauseMenu != null || hovering || paused;
        if (!show || ActiveScreenContext.Instance.GetCurrentScreen() != room)
        {
            if (pauseBubble != null) pauseBubble.Visible = false;
            return;
        }
        if (pauseBubble == null)
        {
            pauseBubble = Ui.Panel(root, "142330FA", Ui.Gold, 10, 7);
            pauseBubble.Name = "MatePlayBubble";
            pauseBubble.MouseFilter = Control.MouseFilterEnum.Ignore;
            var column = Ui.Column(pauseBubble, 4);
            pauseHint = Ui.Text(column, "", 16, Ui.Gold);
            pauseHint.HorizontalAlignment = HorizontalAlignment.Center;
            pauseHint.Name = "MatePlayHint";
            if (host)
            {
                pauseChoice = Ui.Button("", ConfirmPause, 18, true).Into(column);
                pauseChoice.Name = "MatePlayToggle";
            }
            pauseTail = new Polygon2D
            {
                Color = new Color(Ui.Gold),
                Polygon = [new(-9, 0), new(9, 0), new(0, 9)]
            }.Into(pauseBubble);
        }
        pauseBubble.Visible = true;
        pauseHint!.Text = Locale.T(pauseMenu != null ? "pause.scope" :
            paused ? (host ? "pause.resumeHint" : "pause.stopped") : "pause.hover");
        if (pauseChoice != null)
        {
            pauseChoice.Visible = pauseMenu != null;
            pauseChoice.Text = Locale.T(pauseIntent ? "pause.stop" : "pause.start");
            pauseChoice.TooltipText = Locale.T("pause.tip");
        }
        // Canvas transforms differ for the combat room and the HUD.
        var tip = root.GetGlobalTransformWithCanvas().AffineInverse() *
            (anchor.GetGlobalTransformWithCanvas() * new Vector2(anchor.Size.X / 2, 0));
        pauseBubble.ResetSize();
        var size = pauseBubble.Size;
        float x = Math.Clamp(tip.X - size.X / 2, 8, Math.Max(8, root.Size.X - size.X - 8));
        float y = Math.Clamp(tip.Y - size.Y - 15, 8, Math.Max(8, root.Size.Y - size.Y - 16));
        pauseBubble.Position = new(x, y);
        pauseTail!.Position = new(Math.Clamp(tip.X - x, 10, Math.Max(10, size.X - 10)), size.Y);
    }
}
