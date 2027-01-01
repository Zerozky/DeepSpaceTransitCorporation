using TMPro;
using UnityEngine.UI;

namespace DeepSpaceTransit;

public sealed partial class TransitPanel
{
    // Metric hues are stable across previews and settled reports. The sign
    // carries direction. Warnings and loss protection have their own captions.
    private const int Riders = 0x73EFF7, Seats = 0xBFB5FF, Residents = 0xB6E77C;
    private const int Revenue = 0xFFB772, Cost = 0xFF9989, Rent = 0xFFACD7, Income = Teal;

    private static int Served(Traffic plan) => plan.Dispatch ? plan.Trips : 0;
    private static int Operating(Traffic plan) =>
        plan.Dispatch ? plan.Expenses + plan.Maintenance + plan.FleetCost : 0;

    // The total stays readable without color. Only a real change gets a tab
    // and a signed amount, so a wall of +0s never competes with the decision.
    private Image Reading(int x, int y, int w, string name, int tone, int value, int? before = null)
    {
        int change = value - (before ?? value);
        var face = Surface(x, y, w, 73, Grid);
        int tint = before.HasValue && change == 0 ? Dim : tone;
        Box(x + 10, y + 12, 6, 12, tint);
        Label(x + 22, y + 5, w - 30, 26, name, White, 14);
        bool fromZero = before == 0 && change != 0;
        int deltaWidth = change == 0 || fromZero ? 0 : (w - 20) * 4 / 9;
        Number(x + 10, y + 31, w - 20 - deltaWidth, 34, fromZero ? Signed(value) : $"{value:N0}", tint, 23, false);
        if (change != 0)
        {
            if (!fromZero) Number(x + w - 10 - deltaWidth, y + 33, deltaWidth, 30, Signed(change), tone, 16);
            Box(x + 10, y + 70, w - 20, 2, tone);
        }
        return face;
    }

    private TMP_Text Number(int x, int y, int w, int h, string text, int tone, int size, bool right = true)
    {
        var field = Label(x, y, w, h, text, tone, size,
            right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
        field.enableAutoSizing = true;
        field.fontSizeMin = 10;
        field.fontSizeMax = size;
        field.overflowMode = TextOverflowModes.Ellipsis;
        return field;
    }

    private void LabeledValue(int x, int y, int width, string label, string number, int tone, int height = 26)
    {
        int split = width * 55 / 100;
        Label(x, y, split, height, label, Dim, 13);
        Number(x + split, y, width - split, height, number, tone, 15);
    }

    private (TMP_Text title, TMP_Text end) ChangeRow(int y, string name, int before, int after, int tone, bool preview = true)
    {
        int delta = after - before;
        bool changed = preview && delta != 0;
        if (changed) Box(649, y + 5, 3, 16, tone);
        var title = Label(657, y, 102, 26, name, changed ? White : Dim, 14);
        var value = Number(760, y, preview ? 91 : 173, 26, $"{after:N0}", !preview || changed ? tone : Dim, 16);
        var end = preview ? Number(853, y, 80, 26, changed ? Signed(delta) : "—", changed ? tone : Dim, 15) : value;
        return (title, end);
    }
}
