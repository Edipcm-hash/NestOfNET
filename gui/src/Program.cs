using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using NestOfNET.Engine;

namespace NestOfNET
{
    internal sealed class LaunchOptions
    {
        public string RenderPath;
        public string RenderPage = "dashboard";
        public string RenderState = "healthy";
        public bool Demo;
        public bool Smoke;
        public double Width;
        public double Height;
        public string ExecAction;
        public string Language;
        public bool Help;
    }

    internal static class Program
    {
        private const string MutexName = @"Local\NestOfNET.Gui";
        private const string ShowEventName = @"Local\NestOfNET.Show";

        [STAThread]
        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                ServicePointManager.Expect100Continue = false;
            }
            catch { }

            LaunchOptions options;
            UiSettings settings;
            try
            {
                settings = UiSettings.Load();
                if (args.Length > 0 && args[0] == "--engine")
                {
                    Console.WriteLine(GuiPaths.ResolveEngine());
                    return 0;
                }
                options = Parse(args, settings);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                return 2;
            }

            if (options.Help)
            {
                Console.WriteLine(Usage());
                return 0;
            }
            if (args.Length > 0 && args[0] == "--engine")
            {
                Console.WriteLine(GuiPaths.ResolveEngine());
                return 0;
            }
            if (args.Length > 0 && args[0] == "--selftest")
            {
                return GuiSelfTest.Run();
            }
            if (!string.IsNullOrEmpty(options.ExecAction))
            {
                return RunEngine(options.ExecAction);
            }

            if (!string.IsNullOrEmpty(options.RenderPath))
            {
                return RunRender(options, settings);
            }
            if (options.Smoke)
            {
                return RunSmoke(settings);
            }

            bool created;
            using (var mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    try
                    {
                        using (var show = EventWaitHandle.OpenExisting(ShowEventName)) show.Set();
                    }
                    catch { }
                    return 0;
                }
                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    var listener = new Thread(delegate()
                    {
                        while (true)
                        {
                            if (!showEvent.WaitOne()) break;
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                MainWindow window = Application.Current.MainWindow as MainWindow;
                                if (window != null) window.RestoreFromTray();
                            }));
                        }
                    });
                    listener.IsBackground = true;
                    listener.Start();

                    return RunApplication(settings, options);
                }
            }
        }

        private static int RunApplication(UiSettings settings, LaunchOptions options)
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e)
            {
                GuiPaths.WriteCrash(e.Exception);
                MessageBox.Show("Beklenmeyen bir hata oluştu:\n\n" + e.Exception.Message +
                                "\n\nAyrıntılar: " + GuiPaths.CrashLogPath, "NestOfNET",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                if (ex != null) GuiPaths.WriteCrash(ex);
            };

            if (!LoadTheme(app)) return 3;

            MainWindow window;
            try
            {
                window = new MainWindow(settings, options);
            }
            catch (Exception ex)
            {
                GuiPaths.WriteCrash(ex);
                MessageBox.Show("Arayüz yüklenemedi:\n\n" + ex.Message, "NestOfNET",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return 4;
            }
            app.MainWindow = window;
            app.Run(window);
            return 0;
        }

        private static bool LoadTheme(Application app)
        {
            try
            {
                ResourceDictionary theme = Xaml.Load<ResourceDictionary>("NestOfNET.Theme.xaml");
                app.Resources.MergedDictionaries.Add(theme);
                return true;
            }
            catch (Exception ex)
            {
                GuiPaths.WriteCrash(ex);
                MessageBox.Show("Tema yüklenemedi:\n\n" + ex.Message, "NestOfNET",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        private static int RunRender(LaunchOptions options, UiSettings settings)
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (!LoadTheme(app)) return 3;
            var window = new MainWindow(settings, options);
            app.MainWindow = window;
            window.Show();
            try
            {
                app.Run();
            }
            catch (Exception ex)
            {
                GuiPaths.WriteCrash(ex);
                Console.Error.WriteLine(ex.ToString());
                return 5;
            }
            return File.Exists(options.RenderPath) ? 0 : 5;
        }

        private static int RunSmoke(UiSettings settings)
        {
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            if (!LoadTheme(app)) return 3;
            try
            {
                var window = new MainWindow(settings, new LaunchOptions { Smoke = true, RenderPath = null });
                string error;
                if (!window.SmokeCheck(out error))
                {
                    Console.Error.WriteLine("duman testi başarısız: " + error);
                    return 4;
                }
                Console.WriteLine("duman testi: arayüz hazır, motor " + GuiPaths.ResolveEngine());
                window.Close();
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 4;
            }
        }

        private static int RunEngine(string action)
        {
            string engine = GuiPaths.ResolveEngine();
            if (!File.Exists(engine))
            {
                Console.Error.WriteLine("motor bulunamadı: " + engine);
                return 5;
            }
            string mapped;
            switch (action)
            {
                case "connect": mapped = "--connect"; break;
                case "disconnect": mapped = "--disconnect"; break;
                case "status": mapped = "--status"; break;
                case "repair": mapped = "--repair"; break;
                case "uninstall": mapped = "--uninstall"; break;
                case "detect": mapped = "--detect"; break;
                case "diagnose": mapped = "--diagnose"; break;
                default: mapped = "--" + action; break;
            }
            var info = new ProcessStartInfo(engine, mapped);
            info.UseShellExecute = false;
            using (Process process = Process.Start(info))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static LaunchOptions Parse(string[] args, UiSettings settings)
        {
            var options = new LaunchOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--render":
                        if (i + 1 >= args.Length) throw new ArgumentException("--render için dosya gerekli");
                        options.RenderPath = args[++i];
                        break;
                    case "--page":
                        if (i + 1 >= args.Length) throw new ArgumentException("--page için değer gerekli");
                        options.RenderPage = args[++i];
                        break;
                    case "--state":
                        if (i + 1 >= args.Length) throw new ArgumentException("--state için değer gerekli");
                        options.RenderState = args[++i];
                        break;
                    case "--size":
                        if (i + 1 >= args.Length) throw new ArgumentException("--size için değer gerekli");
                        ParseSize(args[++i], options);
                        break;
                    case "--demo": options.Demo = true; break;
                    case "--smoke": options.Smoke = true; break;
                    case "--selftest": break;
                    case "--lang":
                        if (i + 1 >= args.Length) throw new ArgumentException("--lang için değer gerekli");
                        settings.Language = args[++i];
                        options.Language = settings.Language;
                        break;
                    case "--exec":
                        if (i + 1 >= args.Length) throw new ArgumentException("--exec için işlem gerekli");
                        options.ExecAction = args[++i];
                        break;
                    case "--help":
                    case "-h":
                        options.Help = true;
                        break;
                    default:
                        if (arg.StartsWith("-", StringComparison.Ordinal)) throw new ArgumentException("bilinmeyen seçenek: " + arg);
                        break;
                }
            }
            return options;
        }

        private static void ParseSize(string value, LaunchOptions options)
        {
            string[] parts = value.ToLowerInvariant().Split('x');
            if (parts.Length != 2) throw new ArgumentException("--size WxH biçiminde olmalı");
            double width, height;
            if (!double.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out width) ||
                !double.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out height))
                throw new ArgumentException("--size sayı bekliyor");
            options.Width = width;
            options.Height = height;
        }

        private static string Usage()
        {
            var builder = new StringBuilder();
            builder.AppendLine("NestOfNET " + GuiPaths.Version);
            builder.AppendLine();
            builder.AppendLine("  NestOfNET.exe");
            builder.AppendLine("  NestOfNET.exe --smoke");
            builder.AppendLine("  NestOfNET.exe --selftest");
            builder.AppendLine("  NestOfNET.exe --render <png> [--page dashboard|scope|network|logs|settings|about]");
            builder.AppendLine("                [--state healthy|stopped|empty|broken] [--demo] [--size 1280x820]");
            builder.AppendLine("  NestOfNET.exe --exec status|connect|disconnect|repair");
            builder.AppendLine("  NestOfNET.exe --engine");
            return builder.ToString();
        }
    }
}
