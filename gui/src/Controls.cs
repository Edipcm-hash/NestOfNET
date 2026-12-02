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

    /// <summary>Two-series area chart drawn at 60 samples.</summary>
    internal sealed class TrafficGraph : FrameworkElement
    {
        private readonly List<double> _down = new List<double>();
        private readonly List<double> _up = new List<double>();

        public TrafficGraph()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
        }

        public void SetData(IEnumerable<long> down, IEnumerable<long> up)
        {
            _down.Clear();
            _up.Clear();
            if (down != null) foreach (long value in down) _down.Add(Math.Max(0, value));
            if (up != null) foreach (long value in up) _up.Add(Math.Max(0, value));
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth;
            double height = ActualHeight;
            if (width < 20 || height < 20) return;

            var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), 1);
            for (int i = 1; i <= 3; i++)
            {
                double y = height * i / 4.0;
                dc.DrawLine(gridPen, new System.Windows.Point(0, y), new System.Windows.Point(width, y));
            }

            if (_down.Count < 2 && _up.Count < 2)
            {
                var text = new FormattedText("veri bekleniyor",
                    System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 11, new SolidColorBrush(Color.FromArgb(110, 120, 140, 170)),
                    VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(text, new System.Windows.Point((width - text.Width) / 2, (height - text.Height) / 2));
                return;
            }

            double maximum = 1024;
            foreach (double value in _down) maximum = Math.Max(maximum, value);
            foreach (double value in _up) maximum = Math.Max(maximum, value);
            maximum *= 1.18;

            DrawSeries(dc, _down, maximum, Color.FromRgb(77, 225, 193), width, height);
            DrawSeries(dc, _up, maximum, Color.FromRgb(124, 140, 255), width, height);
        }

        private static void DrawSeries(DrawingContext dc, List<double> values, double maximum, Color color, double width, double height)
        {
            if (values.Count < 2) return;
            int count = values.Count;
            double step = width / Math.Max(1, count - 1);

            var line = new StreamGeometry();
            System.Windows.Point last = new System.Windows.Point(0, height);
            using (StreamGeometryContext context = line.Open())
            {
                context.BeginFigure(new System.Windows.Point(0, height), false, false);
                for (int i = 0; i < count; i++)
                {
                    double x = i * step;
                    double y = height - Math.Min(height, values[i] / maximum * height);
                    context.LineTo(new System.Windows.Point(x, y), true, false);
                    last = new System.Windows.Point(x, y);
                }
            }
            line.Freeze();

            var area = new StreamGeometry();
            using (StreamGeometryContext context = area.Open())
            {
                context.BeginFigure(new System.Windows.Point(0, height), true, true);
                for (int i = 0; i < count; i++)
                {
                    double x = i * step;
                    double y = height - Math.Min(height, values[i] / maximum * height);
                    context.LineTo(new System.Windows.Point(x, y), true, false);
                }
                context.LineTo(new System.Windows.Point(width, height), true, false);
            }
            area.Freeze();

            var fill = new LinearGradientBrush(
                Color.FromArgb(66, color.R, color.G, color.B),
                Color.FromArgb(0, color.R, color.G, color.B), 90);
            dc.DrawGeometry(fill, null, area);

            var pen = new Pen(new SolidColorBrush(color), 1.6);
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            dc.DrawGeometry(null, pen, line);

            var glow = new SolidColorBrush(Color.FromArgb(55, color.R, color.G, color.B));
            dc.DrawEllipse(glow, null, last, 5, 5);
            dc.DrawEllipse(new SolidColorBrush(color), null, last, 2.4, 2.4);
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

