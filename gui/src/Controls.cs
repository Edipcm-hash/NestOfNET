using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DrawingIcon = System.Drawing.Icon;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Brush = System.Windows.Media.Brush;
using Image = System.Windows.Controls.Image;

namespace NestOfNET
{
    /// <summary>Custom-drawn connection orb: aurora arcs, state glow and a small nest glyph.</summary>
    internal sealed class StatusOrb : FrameworkElement
    {
        private string _state = "not_installed";
        private bool _busy;
        private double _angle;
        private readonly DispatcherTimer _timer;

        public StatusOrb()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
            _timer = new DispatcherTimer(DispatcherPriority.Render);
            _timer.Interval = TimeSpan.FromMilliseconds(200);
            _timer.Tick += delegate
            {
                _angle = (_angle + (_busy ? 4.5 : 0.7)) % 360;
                InvalidateVisual();
            };
            _timer.Start();
        }

        public void SetState(string state, bool busy)
        {
            string next = state ?? "not_installed";
            if (_state == next && _busy == busy) return;
            _state = next;
            _busy = busy;
            _timer.Interval = TimeSpan.FromMilliseconds(busy ? 50 : 200);
            InvalidateVisual();
        }

        public void StopAnimation() { _timer.Stop(); }

        public void StartAnimation()
        {
            _timer.Interval = TimeSpan.FromMilliseconds(_busy ? 50 : 200);
            if (!_timer.IsEnabled) _timer.Start();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width < 10 || height < 10) return;
            double cx = width / 2.0;
            double cy = height / 2.0;
            double radius = Math.Min(width, height) / 2.0 - 6;

            Color color = StateColor(_state);
            Color dim = Color.FromArgb(26, color.R, color.G, color.B);
            Color glow = Color.FromArgb(70, color.R, color.G, color.B);

            var glowBrush = new RadialGradientBrush
            {
                GradientOrigin = new System.Windows.Point(0.5, 0.5),
                Center = new System.Windows.Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            glowBrush.GradientStops.Add(new GradientStop(glow, 0));
            glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(18, color.R, color.G, color.B), 0.6));
            glowBrush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            dc.DrawEllipse(glowBrush, null, new System.Windows.Point(cx, cy), radius + 8, radius + 8);

            var basePen = new Pen(new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)), 1);
            dc.DrawEllipse(null, basePen, new System.Windows.Point(cx, cy), radius, radius);

            double arcRadius = radius - 7;
            double rotation = _angle * Math.PI / 180.0;
            for (int i = 0; i < 3; i++)
            {
                Color arcColor = i == 0 ? color : (i == 1 ? Color.FromRgb(124, 140, 255) : Color.FromRgb(197, 107, 255));
                byte alpha = (byte)(_state == "not_installed" ? 70 : 215);
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(alpha, arcColor.R, arcColor.G, arcColor.B)), _busy ? 3 : 2.4);
                pen.StartLineCap = PenLineCap.Round;
                pen.EndLineCap = PenLineCap.Round;
                double start = rotation + i * (Math.PI * 2 / 3);
                DrawArc(dc, pen, new System.Windows.Point(cx, cy), arcRadius, start, start + Math.PI * 0.36);
            }

            if (_busy)
            {
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)), 2.6);
                pen.StartLineCap = PenLineCap.Round;
                pen.EndLineCap = PenLineCap.Round;
                double start = -rotation * 2.4;
                DrawArc(dc, pen, new System.Windows.Point(cx, cy), radius - 1, start, start + Math.PI * 0.42);
            }

            double inner = radius * 0.58;
            var innerPen = new Pen(new SolidColorBrush(Color.FromArgb(_state == "not_installed" ? (byte)60 : (byte)130, 255, 255, 255)), 1);
            DrawHexagon(dc, innerPen, new System.Windows.Point(cx, cy), inner);

            double node = Math.Max(2.2, radius * 0.045);
            for (int i = 0; i < 3; i++)
            {
                double angle = rotation * 0.6 + i * (Math.PI * 2 / 3) + Math.PI / 6;
                double px = cx + Math.Cos(angle) * inner;
                double py = cy + Math.Sin(angle) * inner;
                Color nodeColor = i == 0 ? color : (i == 1 ? Color.FromRgb(124, 140, 255) : Color.FromRgb(197, 107, 255));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(220, nodeColor.R, nodeColor.G, nodeColor.B)), null,
                    new System.Windows.Point(px, py), node, node);
            }

            var coreBrush = new SolidColorBrush(Color.FromArgb(235, color.R, color.G, color.B));
            dc.DrawEllipse(coreBrush, null, new System.Windows.Point(cx, cy), node * 1.7, node * 1.7);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(130, 255, 255, 255)), null,
                new System.Windows.Point(cx - node * 0.4, cy - node * 0.4), node * 0.7, node * 0.7);
        }

        private static void DrawHexagon(DrawingContext dc, Pen pen, System.Windows.Point center, double radius)
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                for (int i = 0; i < 6; i++)
                {
                    double angle = -Math.PI / 2 + i * Math.PI / 3;
                    var point = new System.Windows.Point(center.X + Math.Cos(angle) * radius, center.Y + Math.Sin(angle) * radius);
                    if (i == 0) context.BeginFigure(point, false, true);
                    else context.LineTo(point, true, false);
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }

        private static void DrawArc(DrawingContext dc, Pen pen, System.Windows.Point center, double radius, double start, double end)
        {
            var startPoint = new System.Windows.Point(center.X + Math.Cos(start) * radius, center.Y + Math.Sin(start) * radius);
            var endPoint = new System.Windows.Point(center.X + Math.Cos(end) * radius, center.Y + Math.Sin(end) * radius);
            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(startPoint, false, false);
                context.ArcTo(endPoint, new System.Windows.Size(radius, radius), 0, end - start > Math.PI,
                    SweepDirection.Clockwise, true, false);
            }
            geometry.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }

        public static Color StateColor(string state)
        {
            switch (state)
            {
                case "connected": return Color.FromRgb(77, 225, 193);
                case "degraded": return Color.FromRgb(255, 184, 107);
                case "connecting": return Color.FromRgb(124, 140, 255);
                case "error": return Color.FromRgb(255, 107, 129);
                default: return Color.FromRgb(110, 128, 155);
            }
        }
    }

    /// <summary>
    /// Aurora traffic chart: two smooth series, gradient areas, a nice-number Y axis,
    /// time labels, current-point glow and a hover crosshair/tooltip. Rendering happens only
    /// when new samples arrive or the pointer moves, so it stays cheap at 2 s polling.
    /// </summary>
    internal sealed class TrafficGraph : FrameworkElement
    {
        private readonly List<double> _down = new List<double>();
        private readonly List<double> _up = new List<double>();
        private int _hoverIndex = -1;
        private long _dataHash = long.MinValue;
        private int _dataCount = -1;
        private const double PlotRightPadding = 58;
        private const double PlotBottomPadding = 20;
        private const double PlotTopPadding = 8;

        private static readonly Color DownColor = Color.FromRgb(77, 225, 193);
        private static readonly Color UpColor = Color.FromRgb(124, 140, 255);
        private static readonly Color GridColor = Color.FromArgb(22, 225, 235, 255);
        private static readonly Color TextColor = Color.FromArgb(168, 126, 146, 176);

        public TrafficGraph()
        {
            IsHitTestVisible = true;
            SnapsToDevicePixels = false;
        }

        public void SetData(IEnumerable<long> down, IEnumerable<long> up)
        {
            _down.Clear();
            _up.Clear();
            long hash = 17;
            int count = 0;
            if (down != null)
            {
                foreach (long value in down)
                {
                    long clamped = Math.Max(0, value);
                    _down.Add(clamped);
                    hash = hash * 31 + clamped;
                    count++;
                }
            }
            if (up != null)
            {
                foreach (long value in up)
                {
                    long clamped = Math.Max(0, value);
                    _up.Add(clamped);
                    hash = hash * 31 + clamped;
                    count++;
                }
            }
            // The traffic sampler can return the same 60 points between polls; redrawing the
            // graph for an unchanged series was pure layout work.
            if (count == _dataCount && hash == _dataHash) return;
            _dataCount = count;
            _dataHash = hash;
            _hoverIndex = -1;
            InvalidateVisual();
        }

        protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_down.Count < 2 && _up.Count < 2) return;
            double width = ActualWidth;
            double height = ActualHeight;
            double plotWidth = Math.Max(1, width - PlotRightPadding);
            double x = e.GetPosition(this).X;
            int count = Math.Max(_down.Count, _up.Count);
            int index = (int)Math.Round(x / plotWidth * (count - 1));
            index = Math.Max(0, Math.Min(count - 1, index));
            if (index != _hoverIndex)
            {
                _hoverIndex = index;
                InvalidateVisual();
            }
        }

        protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1)
            {
                _hoverIndex = -1;
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width < 40 || height < 40) return;

            double plotWidth = Math.Max(10, width - PlotRightPadding);
            double plotHeight = Math.Max(10, height - PlotTopPadding - PlotBottomPadding);
            double top = PlotTopPadding;
            double bottom = top + plotHeight;

            int count = Math.Max(_down.Count, _up.Count);
            double maximum = 1024;
            for (int i = 0; i < count; i++) maximum = Math.Max(maximum, Math.Max(Value(_down, i), Value(_up, i)));
            maximum = NiceCeiling(maximum * 1.05);

            if (count < 2)
            {
                DrawGrid(dc, plotWidth, top, bottom, maximum);
                var waiting = Text("trafik bekleniyor", 11, TextColor);
                dc.DrawText(waiting, new System.Windows.Point((plotWidth - waiting.Width) / 2, top + plotHeight / 2 - waiting.Height / 2));
                DrawTimeAxis(dc, plotWidth, top, bottom);
                return;
            }

            DrawGrid(dc, plotWidth, top, bottom, maximum);

            var downPoints = BuildPoints(_down, count, plotWidth, top, bottom, maximum);
            var upPoints = BuildPoints(_up, count, plotWidth, top, bottom, maximum);

            DrawArea(dc, upPoints, UpColor, bottom);
            DrawArea(dc, downPoints, DownColor, bottom);
            DrawLine(dc, upPoints, UpColor);
            DrawLine(dc, downPoints, DownColor);

            DrawCurrentDot(dc, downPoints, DownColor);
            DrawCurrentDot(dc, upPoints, UpColor);
            DrawTimeAxis(dc, plotWidth, top, bottom);

            if (_hoverIndex >= 0 && _hoverIndex < count)
                DrawHover(dc, downPoints, upPoints, _hoverIndex, count, plotWidth, top, bottom, width);
        }

        private static double Value(List<double> values, int index)
        {
            return index >= 0 && index < values.Count ? values[index] : 0;
        }

        private System.Windows.Point[] BuildPoints(List<double> values, int count, double width, double top, double bottom, double maximum)
        {
            var points = new System.Windows.Point[count];
            double step = width / Math.Max(1, count - 1);
            for (int i = 0; i < count; i++)
            {
                double value = Value(values, i);
                double y = bottom - Math.Min(1, value / maximum) * (bottom - top);
                points[i] = new System.Windows.Point(i * step, y);
            }
            return points;
        }

        private void DrawArea(DrawingContext dc, System.Windows.Point[] points, Color color, double bottom)
        {
            if (points.Length < 2) return;
            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(new System.Windows.Point(points[0].X, bottom), true, true);
                context.LineTo(points[0], true, false);
                for (int i = 0; i < points.Length - 1; i++)
                {
                    System.Windows.Point p0 = points[Math.Max(0, i - 1)];
                    System.Windows.Point p1 = points[i];
                    System.Windows.Point p2 = points[i + 1];
                    System.Windows.Point p3 = points[Math.Min(points.Length - 1, i + 2)];
                    context.BezierTo(
                        new System.Windows.Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0),
                        new System.Windows.Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0),
                        p2, true, false);
                }
                context.LineTo(new System.Windows.Point(points[points.Length - 1].X, bottom), true, false);
            }
            geometry.Freeze();
            var fill = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(0, 1),
                GradientStops = new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb(92, color.R, color.G, color.B), 0),
                    new GradientStop(Color.FromArgb(30, color.R, color.G, color.B), 0.58),
                    new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1)
                }
            };
            fill.Freeze();
            dc.DrawGeometry(fill, null, geometry);
        }

        private void DrawLine(DrawingContext dc, System.Windows.Point[] points, Color color)
        {
            if (points.Length < 2) return;
            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                context.BeginFigure(points[0], false, false);
                for (int i = 0; i < points.Length - 1; i++)
                {
                    System.Windows.Point p0 = points[Math.Max(0, i - 1)];
                    System.Windows.Point p1 = points[i];
                    System.Windows.Point p2 = points[i + 1];
                    System.Windows.Point p3 = points[Math.Min(points.Length - 1, i + 2)];
                    context.BezierTo(
                        new System.Windows.Point(p1.X + (p2.X - p0.X) / 6.0, p1.Y + (p2.Y - p0.Y) / 6.0),
                        new System.Windows.Point(p2.X - (p3.X - p1.X) / 6.0, p2.Y - (p3.Y - p1.Y) / 6.0),
                        p2, true, false);
                }
            }
            geometry.Freeze();

            var glow = new Pen(new SolidColorBrush(Color.FromArgb(28, color.R, color.G, color.B)), 5);
            glow.LineJoin = PenLineJoin.Round;
            glow.StartLineCap = PenLineCap.Round;
            glow.EndLineCap = PenLineCap.Round;
            glow.Freeze();
            dc.DrawGeometry(null, glow, geometry);

            var line = new Pen(LineBrush(color), 2.0);
            line.LineJoin = PenLineJoin.Round;
            line.StartLineCap = PenLineCap.Round;
            line.EndLineCap = PenLineCap.Round;
            line.Freeze();
            dc.DrawGeometry(null, line, geometry);
        }

        private static Brush LineBrush(Color color)
        {
            Color light = Color.FromRgb(
                (byte)Math.Min(255, color.R + 34),
                (byte)Math.Min(255, color.G + 34),
                (byte)Math.Min(255, color.B + 34));
            var brush = new LinearGradientBrush(color, light, 0);
            brush.Freeze();
            return brush;
        }

        private void DrawCurrentDot(DrawingContext dc, System.Windows.Point[] points, Color color)
        {
            if (points.Length == 0) return;
            System.Windows.Point last = points[points.Length - 1];
            var glow = new SolidColorBrush(Color.FromArgb(50, color.R, color.G, color.B));
            dc.DrawEllipse(glow, null, last, 7, 7);
            var core = new SolidColorBrush(color);
            core.Freeze();
            dc.DrawEllipse(core, null, last, 2.8, 2.8);
        }

        private void DrawGrid(DrawingContext dc, double plotWidth, double top, double bottom, double maximum)
        {
            var grid = new Pen(new SolidColorBrush(GridColor), 1);
            grid.Freeze();
            var strong = new Pen(new SolidColorBrush(Color.FromArgb(34, 225, 235, 255)), 1);
            strong.Freeze();

            for (int i = 0; i <= 3; i++)
            {
                double y = top + (bottom - top) * i / 3.0;
                dc.DrawLine(i == 3 ? strong : grid, new System.Windows.Point(0, y), new System.Windows.Point(plotWidth, y));
                double value = maximum * (3 - i) / 3.0;
                var label = Text(FormatRate(value), 8.5, TextColor);
                dc.DrawText(label, new System.Windows.Point(plotWidth + 8, y - label.Height / 2));
            }

            for (int i = 0; i <= 3; i++)
            {
                double x = plotWidth * i / 3.0;
                dc.DrawLine(grid, new System.Windows.Point(x, top), new System.Windows.Point(x, bottom));
            }
        }

        private void DrawTimeAxis(DrawingContext dc, double plotWidth, double top, double bottom)
        {
            string[] labels = new string[] { "-60 sn", "-40", "-20", "şimdi" };
            for (int i = 0; i < labels.Length; i++)
            {
                var text = Text(labels[i], 8.5, TextColor);
                double x = plotWidth * i / (labels.Length - 1);
                if (i == labels.Length - 1) x -= text.Width;
                else if (i > 0) x -= text.Width / 2;
                dc.DrawText(text, new System.Windows.Point(Math.Max(0, x), bottom + 5));
            }
        }

        private void DrawHover(DrawingContext dc, System.Windows.Point[] down, System.Windows.Point[] up,
            int index, int count, double plotWidth, double top, double bottom, double width)
        {
            if (index < 0 || index >= count) return;
            System.Windows.Point point = index < down.Length ? down[index] : up[index];
            var cross = new Pen(new SolidColorBrush(Color.FromArgb(95, 190, 210, 245)), 1);
            cross.DashStyle = new DashStyle(new double[] { 3, 3 }, 0);
            cross.Freeze();
            dc.DrawLine(cross, new System.Windows.Point(point.X, top), new System.Windows.Point(point.X, bottom));

            if (index < down.Length) DrawHoverDot(dc, down[index], DownColor);
            if (index < up.Length) DrawHoverDot(dc, up[index], UpColor);

            string time = index == count - 1 ? "şimdi" : "-" + (count - 1 - index) + " sn";
            string values = "↓ " + FormatRate(Value(_down, index)) + "   ↑ " + FormatRate(Value(_up, index));
            var timeText = Text(time, 9, Color.FromArgb(220, 225, 235, 255));
            var valueText = Text(values, 9, Color.FromArgb(190, 168, 186, 220));

            double boxWidth = Math.Max(timeText.Width, valueText.Width) + 18;
            double boxHeight = 38;
            double boxX = Math.Max(4, Math.Min(width - boxWidth - 4, point.X - boxWidth / 2));
            double boxY = 3;
            var background = new SolidColorBrush(Color.FromArgb(238, 13, 20, 34));
            var border = new Pen(new SolidColorBrush(Color.FromArgb(90, 110, 140, 200)), 1);
            background.Freeze();
            border.Freeze();
            dc.DrawRoundedRectangle(background, border, new Rect(boxX, boxY, boxWidth, boxHeight), 8, 8);
            dc.DrawText(timeText, new System.Windows.Point(boxX + 9, boxY + 4));
            dc.DrawText(valueText, new System.Windows.Point(boxX + 9, boxY + 17));
        }

        private static void DrawHoverDot(DrawingContext dc, System.Windows.Point point, Color color)
        {
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(50, color.R, color.G, color.B)), null, point, 8, 8);
            dc.DrawEllipse(new SolidColorBrush(color), null, point, 3, 3);
        }

        private FormattedText Text(string value, double size, Color color)
        {
            return new FormattedText(value, System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI"), size,
                new SolidColorBrush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        private static string FormatRate(double value)
        {
            if (value < 1024) return "0 B/s";
            if (value < 1024 * 1024) return (value / 1024).ToString("0.#") + " KB/s";
            return (value / (1024 * 1024)).ToString("0.##") + " MB/s";
        }

        private static double NiceCeiling(double value)
        {
            if (value <= 0) return 1024;
            double exponent = Math.Floor(Math.Log10(value));
            double scale = Math.Pow(10, exponent);
            double fraction = value / scale;
            double nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10;
            return Math.Max(1024, nice * scale);
        }
    }

    internal static class IconCache
    {
        private static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource Get(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null;
            lock (Cache)
            {
                ImageSource cached;
                if (Cache.TryGetValue(exe, out cached)) return cached;
            }
            ImageSource image = Load(exe);
            lock (Cache) { Cache[exe] = image; }
            return image;
        }

        private static ImageSource Load(string exe)
        {
            try
            {
                if (!File.Exists(exe)) return null;
                using (DrawingIcon icon = DrawingIcon.ExtractAssociatedIcon(exe))
                {
                    if (icon == null) return null;
                    using (Bitmap bitmap = icon.ToBitmap())
                    using (var stream = new MemoryStream())
                    {
                        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                        stream.Position = 0;
                        var image = new BitmapImage();
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.StreamSource = stream;
                        image.EndInit();
                        image.Freeze();
                        return image;
                    }
                }
            }
            catch { return null; }
        }

        public static string FindDiscord()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            try
            {
                string[] roots = new string[]
                {
                    Path.Combine(local, "Discord"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Discord"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Discord")
                };
                foreach (string root in roots)
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (string directory in Directory.GetDirectories(root, "app-*"))
                    {
                        string exe = Path.Combine(directory, "Discord.exe");
                        if (File.Exists(exe)) return exe;
                    }
                    string direct = Path.Combine(root, "Discord.exe");
                    if (File.Exists(direct)) return direct;
                }
            }
            catch { }
            return "";
        }
    }

    internal static class Shortcut
    {
        public static bool CreateStartMenu(string exePath, out string error)
        {
            error = "";
            try
            {
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Start Menu\Programs\NestOfNET");
                Directory.CreateDirectory(folder);
                string linkPath = Path.Combine(folder, "NestOfNET.lnk");
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) { error = "WScript.Shell yok"; return false; }
                object shell = Activator.CreateInstance(shellType);
                object link = shellType.InvokeMember("CreateShortcut",
                    System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
                Type linkType = link.GetType();
                linkType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, link, new object[] { exePath });
                linkType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(exePath) });
                linkType.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, link, new object[] { exePath + ",0" });
                linkType.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, link, new object[] { "NestOfNET - tek yuva, tüm bağlantılar" });
                linkType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, link, null);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}

