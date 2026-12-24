using System;
using Godot;

namespace SpireMate;

internal sealed partial class Inspector
{
    private Journal.Note? alert;
    private Label? alertText;
    private Control? bubble;
    private ulong alertUntil;
    private string? alertLanguage;

    // Attached to the viewer layer but independent of whether F8 is open.
    // No focus or mouse targets: an alert cannot swallow an event selection.
    private void UpdateAlert(ulong now)
    {
        if (alert == null || now >= alertUntil)
        {
            alert = Journal.NextAlert();
            if (alert == null)
            {
                if (bubble != null) bubble.Visible = false;
                return;
            }
            alertUntil = now + 6500;
            alertLanguage = null;
        }
        if (bubble == null)
        {
            bubble = new Control { Name = "MateTimeoutBubble", MouseFilter = Control.MouseFilterEnum.Ignore }.Into(root);
            var panel = Ui.Panel(bubble, "25313BFC", Ui.Gold, 16, 12);
            panel.MouseFilter = Control.MouseFilterEnum.Ignore;
            panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            alertText = Ui.Text(panel, "", 18);
            alertText.Name = "MateTimeoutMessage";
            alertText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            var tail = new Polygon2D
            {
                Color = new Color(Ui.Gold), Polygon = [new(0, 0), new(23, 0), new(18, -12)]
            }.Into(bubble);
            bubble.Resized += () => tail.Position = new(bubble.Size.X - 72, 0);
        }
        float width = Math.Max(1, Math.Min(428, root.Size.X - 40));
        // Let word wrapping measure the final line width even on the first
        // frame, before the parent PanelContainer has performed a layout pass.
        if (alertLanguage != Locale.Language || bubble.Size.X != width)
        {
            alertLanguage = Locale.Language;
            alertText!.Size = new(Math.Max(1, width - 34), 1);
            alertText!.Text = alert.Display;
        }
        bubble.Visible = true;
        bubble.Size = new(width, Math.Max(70, alertText!.GetCombinedMinimumSize().Y + 26));
        float right = root.Size.X - 20;
        if (window.Visible && window.Position.X > width + 30) right = Math.Min(right, window.Position.X - 12);
        bubble.Position = new(right - width, Math.Min(170, Math.Max(14, root.Size.Y - bubble.Size.Y - 12)));
    }
}
