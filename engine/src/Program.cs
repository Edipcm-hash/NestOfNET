using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.ServiceProcess;
using System.Text;

namespace NestOfNET.Engine
{
    internal sealed class CliOptions
    {
        public bool Host;
        public bool Boot;
        public bool Service;
        public bool InstallService;
        public bool UninstallService;
        public bool ServiceStatus;
        public bool LeakArm;
        public bool LeakDisarm;
        public bool LeakStatus;
        public bool Connect;
        public bool Disconnect;
        public bool Status;
        public bool Repair;
        public bool Uninstall;
        public bool Purge;
        public bool Detect;
        public bool Diagnose;
        public bool TestEndpoints;
        public bool Guard;
        public bool Frag;
        public bool SelfTest;
        public bool Version;
        public bool Help;
        public bool Json;
        public bool NoElevate;
        public bool Elevated;
        public bool DryRun;
        public bool ForceAccount;
        public bool List;
        public bool Yes;
        public bool Lan;
        public string Mode = "";
        public string Endpoint = "";
        public string ScopeFile = "";
        public string Exe = "";
        public string Bundle = "";
        public string LogPath = "";
        public string FragMode = "tlsrec";
        public string DataDir = "";
        public int Port;
        public int Delay = 3;

        public static CliOptions Parse(string[] args)
        {
            var options = new CliOptions();
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--host": options.Host = true; break;
                    case "--boot": options.Boot = true; break;
                    case "--service": options.Service = true; break;
                    case "--install-service": options.InstallService = true; break;
                    case "--uninstall-service": options.UninstallService = true; break;
                    case "--service-status": options.ServiceStatus = true; break;
                    case "--leak-arm": options.LeakArm = true; break;
                    case "--leak-disarm": options.LeakDisarm = true; break;
                    case "--leak-status": options.LeakStatus = true; break;
                    case "--connect": options.Connect = true; break;
                    case "--disconnect": options.Disconnect = true; break;
                    case "--status": options.Status = true; break;
                    case "--repair": options.Repair = true; break;
                    case "--uninstall": options.Uninstall = true; break;
                    case "--purge": options.Purge = true; break;
                    case "--detect": options.Detect = true; break;
                    case "--diagnose": options.Diagnose = true; break;
                    case "--test-endpoints": options.TestEndpoints = true; break;
                    case "--guard": options.Guard = true; break;
                    case "--frag": options.Frag = true; break;
                    case "--selftest": options.SelfTest = true; break;
                    case "--version": options.Version = true; break;
                    case "--help": options.Help = true; break;
                    case "-h": options.Help = true; break;
                    case "--json": options.Json = true; break;
                    case "--no-elevate": options.NoElevate = true; break;
                    case "--elevated": options.Elevated = true; break;
                    case "--dry-run": options.DryRun = true; break;
                    case "--force-account": options.ForceAccount = true; break;
                    case "--list": options.List = true; break;
                    case "--yes": options.Yes = true; break;
                    case "--lan": options.Lan = true; break;
                    case "--mode": options.Mode = Next(args, ref i, arg); break;
                    case "--endpoint": options.Endpoint = Next(args, ref i, arg); break;
                    case "--scope": options.ScopeFile = Next(args, ref i, arg); break;
                    case "--exe": options.Exe = Next(args, ref i, arg); break;
                    case "--bundle": options.Bundle = Next(args, ref i, arg); break;
                    case "--log": options.LogPath = Next(args, ref i, arg); break;
                    case "--frag-mode": options.FragMode = Next(args, ref i, arg); break;
                    case "--data-dir": options.DataDir = Next(args, ref i, arg); break;
                    case "--port": options.Port = ParseInt(Next(args, ref i, arg), 0, arg); break;
                    case "--delay": options.Delay = ParseInt(Next(args, ref i, arg), 3, arg); break;
                    default:
                        if (arg.StartsWith("-", StringComparison.Ordinal))
                            throw new ArgumentException("bilinmeyen seçenek: " + arg);
                        break;
                }
            }
            return options;
        }

        private static string Next(string[] args, ref int index, string option)
        {
            if (index + 1 >= args.Length) throw new ArgumentException(option + " için değer gerekli");
            index++;
            return args[index];
        }

        private static int ParseInt(string value, int fallback, string option)
        {
            int parsed;
            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return parsed;
            throw new ArgumentException(option + " sayı bekliyor: " + value);
        }

        public static string Usage()
        {
            var builder = new StringBuilder();
            builder.AppendLine("NestOfNET motoru " + AppInfo.Version);
            builder.AppendLine();
            builder.AppendLine("  NestOfNET.Engine.exe --host [--boot] [--lan]");
            builder.AppendLine("  NestOfNET.Engine.exe --service | --install-service | --uninstall-service | --service-status");
            builder.AppendLine("  NestOfNET.Engine.exe --leak-arm | --leak-disarm | --leak-status");
            builder.AppendLine("  NestOfNET.Engine.exe --connect [--mode auto|warp|dpi] [--endpoint IP:PORT]");
            builder.AppendLine("                              [--scope dosya.json] [--dry-run] [--force-account] [--json]");
            builder.AppendLine("  NestOfNET.Engine.exe --disconnect|--repair|--status|--uninstall [--json]");
            builder.AppendLine("  NestOfNET.Engine.exe --purge [--json]   (servis + TUN + firewall + tüm veriler)");
            builder.AppendLine("  NestOfNET.Engine.exe --detect [--json] [--list] [--exe yol]");
            builder.AppendLine("  NestOfNET.Engine.exe --diagnose [--json]");
            builder.AppendLine("  NestOfNET.Engine.exe --test-endpoints [--json]");
            builder.AppendLine("  NestOfNET.Engine.exe --guard");
            builder.AppendLine("  NestOfNET.Engine.exe --frag --port <n> [--log dosya] [--mode tlsrec|tlsrec3] [--delay ms]");
            builder.AppendLine("  NestOfNET.Engine.exe --selftest | --version");
            return builder.ToString();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                ServicePointManager.Expect100Continue = false;
            }
            catch { }

            CliOptions options;
            try
            {
                options = CliOptions.Parse(args);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.Message);
                Console.Error.WriteLine(CliOptions.Usage());
                return 2;
            }

            if (options.Help || args.Length == 0)
            {
                Console.WriteLine(CliOptions.Usage());
                return args.Length == 0 ? 2 : 0;
            }
            if (!string.IsNullOrEmpty(options.DataDir)) Paths.UseDataDir(options.DataDir);
            if (options.SelfTest) return SelfTest.Run();
            if (options.Version)
            {
                Console.WriteLine("NestOfNET.Engine " + AppInfo.Version);
                return 0;
            }
            if (options.Frag) return Commands.Frag(options);
            if (options.Service)
            {
                try
                {
                    ServiceBase.Run(new NestService());
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Servis baslatilamadi: " + ex.Message);
                    return 7;
                }
            }

            bool quiet = options.Json;
            Progress.ConsoleEnabled = !quiet;
            try
            {
                Paths.EnsureDirectories();
                Log.Init(Paths.HostLogPath, "NestOfNET", !quiet);
            }
            catch { }

            bool needsAdmin = options.Connect && !options.DryRun || options.Disconnect || options.Repair ||
                              options.Uninstall || options.Host || options.TestEndpoints ||
                              options.InstallService || options.UninstallService ||
                              options.LeakArm || options.LeakDisarm || options.Purge;
            if (needsAdmin && !Native.IsAdmin())
            {
                if (options.NoElevate)
                {
                    Console.Error.WriteLine("Bu işlem yönetici hakkı gerektirir.");
                    return 3;
                }
                if (!options.Elevated)
                {
                    return Elevation.Relaunch(args);
                }
            }

            try
            {
                if (options.Host) return Commands.Host(options);
                if (options.InstallService) return Commands.InstallService(options);
                if (options.UninstallService) return Commands.UninstallService(options);
                if (options.ServiceStatus) return Commands.ServiceStatus(options);
                if (options.LeakArm) return Commands.LeakArm(options);
                if (options.LeakDisarm) return Commands.LeakDisarm(options);
                if (options.LeakStatus) return Commands.LeakStatus(options);
                if (options.Connect) return Commands.Connect(options);
                if (options.Disconnect) return Commands.Disconnect(options);
                if (options.Status) return Commands.Status(options);
                if (options.Repair) return Commands.Repair(options);
                if (options.Uninstall) return Commands.Uninstall(options);
                if (options.Purge) return Commands.Purge(options);
                if (options.Detect) return Commands.Detect(options);
                if (options.Diagnose) return Commands.Diagnose(options);
                if (options.TestEndpoints) return Commands.TestEndpoints(options);
                if (options.Guard) return Commands.Guard(options);
                Console.Error.WriteLine("Bir işlem seçin. --help");
                return 2;
            }
            catch (Exception ex)
            {
                Log.Error("Beklenmeyen hata: " + ex);
                Console.Error.WriteLine("Hata: " + ex.Message);
                return 7;
            }
        }
    }
}
