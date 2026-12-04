using System;
using System.Globalization;
using System.IO;
using NestOfNET.Engine;

namespace NestOfNET
{
    internal static class GuiPaths
    {
        public const string Version = "2.0.0";

        public static string AppDir
        {
            get
            {
                try { return Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName); }
                catch { return AppDomain.CurrentDomain.BaseDirectory; }
            }
        }

        public static bool Portable
        {
            get { return File.Exists(Path.Combine(AppDir, "portable.txt")); }
        }

        public static string DataDir
        {
            get
            {
                string overridePath = Environment.GetEnvironmentVariable("NEST_DATA_DIR");
                if (!string.IsNullOrEmpty(overridePath)) return overridePath;
                if (Portable) return Path.Combine(AppDir, "data");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NestOfNET");
            }
        }

        public static string UserDir
        {
            get
            {
                string overridePath = Environment.GetEnvironmentVariable("NEST_USER_DIR");
                if (!string.IsNullOrEmpty(overridePath)) return overridePath;
                if (Portable) return Path.Combine(AppDir, "data");
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NestOfNET");
            }
        }

        public static string UiSettingsPath { get { return Path.Combine(UserDir, "ui.json"); } }
        public static string CrashLogPath { get { return Path.Combine(UserDir, "crash.log"); } }
        public static string ScopeLocalPath { get { return Path.Combine(UserDir, "scope.local.json"); } }
        public static string TokenPath { get { return Path.Combine(DataDir, "control.token"); } }
        public static string StatePath { get { return Path.Combine(DataDir, "state.json"); } }
        public static string ProgressPath { get { return Path.Combine(DataDir, "progress.jsonl"); } }
        public static string EnginePath { get { return Path.Combine(AppDir, "NestOfNET.Engine.exe"); } }
        public static string DataEnginePath { get { return Path.Combine(DataDir, "NestOfNET.Engine.exe"); } }
        public static string EngineCacheDir { get { return Path.Combine(UserDir, "engine", Version); } }
        public static string EngineCachePath { get { return Path.Combine(EngineCacheDir, "NestOfNET.Engine.exe"); } }
        public static string LogPath(string name)
        {
            string[] names = new string[]
            {
                Path.Combine(DataDir, "host.log"),
                Path.Combine(DataDir, "tunnel.log"),
                Path.Combine(DataDir, "frag.log"),
                Path.Combine(DataDir, "guard.log")
            };
            int index = 0;
            if (name == "tunnel") index = 1;
            else if (name == "frag") index = 2;
            else if (name == "guard") index = 3;
            return names[index];
        }

        public static void EnsureDirectories()
        {
            try { Directory.CreateDirectory(UserDir); } catch { }
        }

        public static string ResolveEngine()
        {
            string beside = EnginePath;
            if (File.Exists(beside)) return beside;
            string data = DataEnginePath;
            if (File.Exists(data)) return data;
            if (File.Exists(EngineCachePath)) return EngineCachePath;
            return ExtractEmbeddedEngine();
        }

        private static string ExtractEmbeddedEngine()
        {
            try
            {
                Directory.CreateDirectory(EngineCacheDir);
                using (Stream stream = typeof(GuiPaths).Assembly.GetManifestResourceStream("NestOfNET.EnginePayload.exe"))
                {
                    if (stream == null) return besideFallback();
                    using (var file = new FileStream(EngineCachePath + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None))
                        stream.CopyTo(file);
                    if (File.Exists(EngineCachePath)) File.Delete(EngineCachePath);
                    File.Move(EngineCachePath + ".tmp", EngineCachePath);
                }
                return EngineCachePath;
            }
            catch
            {
                return besideFallback();
            }
        }

        private static string besideFallback()
        {
            try
            {
                string repo = Path.GetFullPath(Path.Combine(AppDir, "..", "dist", "NestOfNET.Engine.exe"));
                if (File.Exists(repo)) return repo;
                string repo2 = Path.GetFullPath(Path.Combine(AppDir, "..", "engine", "dist", "NestOfNET.Engine.exe"));
                if (File.Exists(repo2)) return repo2;
            }
            catch { }
            return EnginePath;
        }

        public static void WriteCrash(Exception exception)
        {
            try
            {
                Directory.CreateDirectory(UserDir);
                File.AppendAllText(CrashLogPath,
                    "=== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " ===\r\n" +
                    exception + "\r\n\r\n");
            }
            catch { }
        }
    }

    internal sealed class UiSettings
    {
        public string Language = "tr";
        public bool TrayEnabled = true;
        public bool Notifications = true;
        public bool AutoConnect = true;
        public bool AutoFallback = true;
        public bool KillSwitch = true;
        public bool LanAccess;
        public double Width = 1280;
        public double Height = 820;
        public bool Maximized;
        public string LastPage = "dashboard";

        public static UiSettings Load()
        {
            var settings = new UiSettings();
            JsonObject json = Json.ReadFile(GuiPaths.UiSettingsPath);
            if (json == null) return settings;
            settings.Language = json.GetString("language", "tr");
            settings.TrayEnabled = json.GetBool("tray", true);
            settings.Notifications = json.GetBool("notifications", true);
            settings.AutoConnect = json.GetBool("autoConnect", true);
            settings.AutoFallback = json.GetBool("autoFallback", true);
            settings.KillSwitch = json.GetBool("killSwitch", true);
            settings.LanAccess = json.GetBool("lanAccess", false);
            settings.Width = json.GetInt("width", 1280);
            settings.Height = json.GetInt("height", 820);
            settings.Maximized = json.GetBool("maximized", false);
            settings.LastPage = json.GetString("lastPage", "dashboard");
            if (settings.Width < 1080) settings.Width = 1080;
            if (settings.Height < 700) settings.Height = 700;
            return settings;
        }

        public void Save()
        {
            try
            {
                var json = new JsonObject();
                json["language"] = Language;
                json["tray"] = TrayEnabled;
                json["notifications"] = Notifications;
                json["autoConnect"] = AutoConnect;
                json["autoFallback"] = AutoFallback;
                json["killSwitch"] = KillSwitch;
                json["lanAccess"] = LanAccess;
                json["width"] = (int)Width;
                json["height"] = (int)Height;
                json["maximized"] = Maximized;
                json["lastPage"] = LastPage;
                Json.WriteFile(GuiPaths.UiSettingsPath, json);
            }
            catch { }
        }
    }
}

