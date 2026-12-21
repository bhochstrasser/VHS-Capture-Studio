using System;
using System.Windows;
using System.Windows.Media;

namespace Studio;

public sealed class LevelBar : FrameworkElement
{
    private int lit, hold;
    private static readonly Brush[] colors =
        { Brushes.MediumSeaGreen, Brushes.Goldenrod, Brushes.OrangeRed };

    private static int Segments(double db) => Math.Clamp((int)Math.Ceiling((db + 60) / 2), 0, 30);

    internal void Set(PeakMeter meter)
    {
        int value = Segments(meter.LevelDb), marker = Segments(meter.MarkerDb);
        if (value == lit && marker == hold) return;
        lit = value;
        hold = marker;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double step = ActualWidth / 30;
        for (int i = 0; i < 30; ++i)
        {
            var brush = colors[i >= 27 ? 2 : i >= 21 ? 1 : 0];
            if (i >= lit) drawing.PushOpacity(.18);
            drawing.DrawRoundedRectangle(brush, null,
                new Rect(step * i, 0, Math.Max(0, step - 1.5), ActualHeight), 1, 1);
            if (i >= lit) drawing.Pop();
        }
        if (hold > 0)
            drawing.DrawRectangle(TryFindResource("Ink") as Brush ?? Brushes.White, null,
                new Rect(Math.Max(0, step * hold - 3), 0, 2, ActualHeight));
    }
}
