namespace OldMu.Launcher;

using System.Drawing.Drawing2D;

/// <summary>Light positions and animation timings follow the site's frost-aura.svg.</summary>
internal static class FrostLight
{
    private static readonly PointF[] Blade = [new(1061, 557), new(998, 590), new(918, 617), new(785, 650), new(615, 682), new(381, 733)];
    private static readonly PointF[] LowerEdge = [new(1102, 658), new(1020, 687), new(874, 729), new(699, 774), new(560, 808)];

    /// <summary>Mirrors the original 1942 by 809 artwork coordinates together with the knight.</summary>
    internal static void PaintKnight(Graphics g, Rectangle art, int width, double seconds)
    {
        var state = g.Save();
        g.SetClip(Rectangle.FromLTRB(0, art.Top, width, art.Bottom), CombineMode.Intersect);
        g.TranslateTransform(width - art.X, art.Y);
        g.ScaleTransform(-art.Width / 1942f, art.Height / 809f);

        var eyes = (float)(0.14 + (0.86 * Math.Pow(0.5 + (0.5 * Math.Cos((seconds - 1.3) * Math.PI / 2)), 2)));
        Glow(g, 1116, 196, 68, 43, 19, eyes);
        Glow(g, 1178, 191, 64, 41, -30, eyes);
        Glow(g, 1116, 196, 108, 4, 19, eyes);
        Glow(g, 1178, 191, 102, 4, -30, eyes);
        Glow(g, 1147, 194, 175, 2.4f, -4, eyes);

        var cycle = (float)(seconds % 3 / 3);
        var light = (float)(0.52 + (0.42 * Math.Cos((cycle - 0.35) * Math.Tau)));
        Spark(g, 1001, 377, 67, 15, light);
        Spark(g, 1531, 240, 36, 0, light);
        Spark(g, 1191, 593, 83, -9, 1 - (0.8f * light));
        Spark(g, 1648, 501, 38, 0, 1 - (0.8f * light));
        Glow(g, 850, 681, 507, 151, -12, 0.12f + (0.28f * light), true);
        Glow(g, 820, 641, 449, 28, -12, 0.58f);
        Glow(g, 832, 721, 370, 31, -12, 0.48f);
        var x = 1330 - (1130 * cycle / 0.76f);
        if (x > 200)
        {
            using var wave = new LinearGradientBrush(new PointF(x - 1200, 0), new PointF(x + 1200, 0), Color.Transparent, Color.Transparent);
            wave.InterpolationColors = new ColorBlend
            {
                Positions = [0, 0.42f, 0.48f, 0.5f, 0.52f, 0.58f, 1],
                Colors = [Color.Transparent, Color.Transparent, Color.FromArgb(155, Color.Cyan), Color.White, Color.FromArgb(155, Color.Cyan), Color.Transparent, Color.Transparent],
            };
            using var beam = new Pen(wave, 5) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLines(beam, Blade);
            g.DrawLines(beam, LowerEdge);
            wave.InterpolationColors = new ColorBlend
            {
                Positions = [0, 0.42f, 0.5f, 0.58f, 1],
                Colors = [Color.Transparent, Color.Transparent, Color.FromArgb(42, Color.Cyan), Color.Transparent, Color.Transparent],
            };
            beam.Brush = wave;
            beam.Width = 19;
            g.DrawLines(beam, Blade);
            g.DrawLines(beam, LowerEdge);
            for (var i = 1; i < Blade.Length; i++)
            {
                var a = Blade[i - 1];
                var b = Blade[i];
                if (x <= a.X && x >= b.X)
                {
                    var y = a.Y + ((b.Y - a.Y) * (x - a.X) / (b.X - a.X));
                    Spark(g, x, y, 62, -12, Math.Clamp(Math.Min(1061 - x, x - 381) / 100, 0, 1));
                    break;
                }
            }
        }

        g.Restore(state);
    }

    /// <summary>Clips the travelling reflection to the bevel, underneath the button text.</summary>
    internal static void PaintReflection(Graphics g, Rectangle box, Point[] outline, Color accent, double phase, bool active)
    {
        var progress = active ? phase % 1.65 / 1.0725 : phase % 6 / 2.1;
        if (progress >= 1)
        {
            return;
        }

        var radius = box.Width * 0.18f;
        var center = box.Left - (2 * radius) + ((box.Width + (4 * radius)) * (float)progress);
        using var stripe = new LinearGradientBrush(new PointF(center - box.Width * 2, 0), new PointF(center + box.Width * 2, 0), Color.Transparent, Color.Transparent);
        stripe.InterpolationColors = new ColorBlend
        {
            Positions = [0, 0.455f, 0.491f, 0.5f, 0.545f, 1],
            Colors = [Color.Transparent, Color.Transparent, Color.FromArgb(active ? 135 : 88, Color.White), Color.FromArgb(75, accent), Color.Transparent, Color.Transparent],
        };
        stripe.TranslateTransform(0.45f * (box.Y + box.Height / 2f), 0);
        using var skew = new Matrix(1, 0, -0.45f, 1, 0, 0);
        stripe.MultiplyTransform(skew, MatrixOrder.Append);
        g.FillPolygon(stripe, outline);
    }

    private static void Spark(Graphics g, float x, float y, float radius, float angle, float intensity)
    {
        Glow(g, x, y, radius, radius, angle, intensity * 0.8f);
        Glow(g, x, y, radius, 3, angle, intensity);
        Glow(g, x, y, radius * 0.64f, 3, angle + 90, intensity);
    }

    private static void Glow(Graphics g, float x, float y, float rx, float ry, float angle, float intensity, bool haze = false)
    {
        var state = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(angle);
        using var ellipse = new GraphicsPath();
        ellipse.AddEllipse(-rx, -ry, rx * 2, ry * 2);
        using var brush = new PathGradientBrush(ellipse);
        brush.InterpolationColors = new ColorBlend
        {
            Positions = [0, 0.46f, 0.78f, 0.91f, 1],
            Colors =
            [
                Color.FromArgb(0, 0, 122, 255),
                Color.FromArgb((int)(98 * intensity), 0, 187, 255),
                Color.FromArgb((int)(240 * intensity), 6, 250, 255),
                Color.FromArgb((int)(255 * intensity), haze ? 6 : 191, 255, 255),
                Color.FromArgb((int)(255 * intensity), haze ? Color.Cyan : Color.White),
            ],
        };
        g.FillPath(brush, ellipse);
        g.Restore(state);
    }
}
