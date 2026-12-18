using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RevitMCP.Addin.UI
{
    /// <summary>
    /// Renders crisp vector WPF icons matching the HTL TOOL Ribbon aesthetic (no external PNG files needed).
    /// </summary>
    public static class IconFactory
    {
        public static BitmapSource CreateBridgeIcon(int size, bool active = true)
        {
            Color c1 = active ? Color.FromRgb(16, 185, 129) : Color.FromRgb(100, 116, 139);
            Color c2 = active ? Color.FromRgb(4, 120, 87) : Color.FromRgb(51, 65, 85);

            return RenderCanvas(size, dc =>
            {
                DrawRoundedBackground(dc, c1, c2);

                var whitePen = MakePen(Colors.White, 3.2);
                var accentBrush = new SolidColorBrush(Color.FromRgb(253, 224, 71));
                accentBrush.Freeze();

                // Left & right nodes + connecting bridge arc
                dc.DrawEllipse(Brushes.White, null, new Point(16, 36), 5.5, 5.5);
                dc.DrawEllipse(Brushes.White, null, new Point(48, 36), 5.5, 5.5);
                dc.DrawEllipse(accentBrush, null, new Point(32, 18), 6.0, 6.0);

                dc.DrawLine(whitePen, new Point(20, 32), new Point(28, 22));
                dc.DrawLine(whitePen, new Point(44, 32), new Point(36, 22));
                dc.DrawLine(whitePen, new Point(21.5, 36), new Point(42.5, 36));

                // Subtle signal waves at bottom
                var wavePen = MakePen(Color.FromArgb(200, 255, 255, 255), 2.4);
                dc.DrawLine(wavePen, new Point(22, 48), new Point(42, 48));
            });
        }

        public static BitmapSource CreateConsoleIcon(int size)
        {
            return RenderCanvas(size, dc =>
            {
                DrawRoundedBackground(dc, Color.FromRgb(59, 130, 246), Color.FromRgb(29, 78, 216));

                var framePen = MakePen(Colors.White, 2.6);
                dc.DrawRoundedRectangle(
                    new SolidColorBrush(Color.FromArgb(45, 0, 0, 0)),
                    framePen,
                    new Rect(11, 13, 42, 38),
                    6,
                    6);

                var promptPen = MakePen(Color.FromRgb(110, 231, 183), 3.0);
                dc.DrawLine(promptPen, new Point(18, 25), new Point(25, 31));
                dc.DrawLine(promptPen, new Point(25, 31), new Point(18, 37));

                var linePen = MakePen(Colors.White, 2.8);
                dc.DrawLine(linePen, new Point(29, 37), new Point(45, 37));
                dc.DrawLine(linePen, new Point(29, 27), new Point(41, 27));
            });
        }

        public static BitmapSource CreateScriptShieldIcon(int size)
        {
            return RenderCanvas(size, dc =>
            {
                DrawRoundedBackground(dc, Color.FromRgb(245, 158, 11), Color.FromRgb(180, 83, 9));

                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(new Point(32, 11), true, true);
                    ctx.LineTo(new Point(50, 18), true, false);
                    ctx.LineTo(new Point(47, 38), true, false);
                    ctx.LineTo(new Point(32, 53), true, false);
                    ctx.LineTo(new Point(17, 38), true, false);
                    ctx.LineTo(new Point(14, 18), true, false);
                }
                geo.Freeze();

                dc.DrawGeometry(
                    new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                    MakePen(Colors.White, 2.6),
                    geo);

                // Code brackets "< >"
                var codePen = MakePen(Colors.White, 2.8);
                dc.DrawLine(codePen, new Point(27, 26), new Point(21, 32));
                dc.DrawLine(codePen, new Point(21, 32), new Point(27, 38));
                dc.DrawLine(codePen, new Point(37, 26), new Point(43, 32));
                dc.DrawLine(codePen, new Point(43, 32), new Point(37, 38));
            });
        }

        private static BitmapSource RenderCanvas(int targetSize, System.Action<DrawingContext> drawAction)
        {
            double scale = targetSize / 64.0;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(scale, scale));
                drawAction(dc);
                dc.Pop();
            }

            var rtb = new RenderTargetBitmap(targetSize, targetSize, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        private static void DrawRoundedBackground(DrawingContext dc, Color topLeft, Color bottomRight)
        {
            var bg = new LinearGradientBrush(topLeft, bottomRight, new Point(0, 0), new Point(1, 1));
            bg.Freeze();
            var border = MakePen(Color.FromArgb(140, 255, 255, 255), 1.8);
            dc.DrawRoundedRectangle(bg, border, new Rect(3, 3, 58, 58), 13, 13);

            var gloss = new LinearGradientBrush(
                Color.FromArgb(70, 255, 255, 255),
                Color.FromArgb(0, 255, 255, 255),
                new Point(0, 0),
                new Point(0.5, 0.7));
            gloss.Freeze();
            dc.DrawRoundedRectangle(gloss, null, new Rect(5, 5, 54, 24), 10, 10);
        }

        private static Pen MakePen(Color color, double thickness)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            var pen = new Pen(brush, thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            return pen;
        }
    }
}
