using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace NestOfNET.Engine
{
    internal sealed class BrowserInfo
    {
        public bool Ok;
        public string Name = "";
        public string Family = "other";
        public string Exe = "";
        public string ProgId = "";
        public string Source = "";
        public string Reason = "";
        public string Detail = "";
        public List<string> ProcessNames = new List<string>();
        public string PathRegex = "";
        public List<BrowserCandidate> Candidates = new List<BrowserCandidate>();

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["ok"] = Ok;
            json["name"] = Name;
            json["family"] = Family;
            json["exe"] = Exe;
            json["progId"] = ProgId;
            json["source"] = Source;
            json["reason"] = Reason;
            json["detail"] = Detail;
            json["processNames"] = Util.ToObjectArray(ProcessNames);
            json["pathRegex"] = PathRegex;
            var candidates = new List<object>();
            foreach (BrowserCandidate candidate in Candidates) candidates.Add(candidate.ToJson());
            json["candidates"] = candidates;
            return json;
        }
    }

    internal sealed class BrowserCandidate
    {
        public string Name = "";
        public string Family = "other";
        public string Exe = "";

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["name"] = Name;
            json["family"] = Family;
            json["exe"] = Exe;
            return json;
        }
    }

    internal static class BrowserDetector
    {
        private sealed class Family
        {
            public string Id;
            public string Display;
            public string ExeName;
            public string[] Paths;
            public string[] ProcessNames;
        }

        private static readonly Family[] Families = new Family[]
        {
            new Family { Id = "brave", Display = "Brave", ExeName = "brave.exe", ProcessNames = new string[] { "brave.exe" },
                Paths = new string[] { @"\BraveSoftware\Brave-Browser\Application\brave.exe" } },
            new Family { Id = "chrome", Display = "Google Chrome", ExeName = "chrome.exe", ProcessNames = new string[] { "chrome.exe" },
                Paths = new string[] { @"\Google\Chrome\Application\chrome.exe" } },
            new Family { Id = "edge", Display = "Microsoft Edge", ExeName = "msedge.exe", ProcessNames = new string[] { "msedge.exe" },
                Paths = new string[] { @"\Microsoft\Edge\Application\msedge.exe" } },
            new Family { Id = "firefox", Display = "Firefox", ExeName = "firefox.exe", ProcessNames = new string[] { "firefox.exe" },
                Paths = new string[] { @"\Mozilla Firefox\firefox.exe" } },
            new Family { Id = "opera", Display = "Opera", ExeName = "opera.exe", ProcessNames = new string[] { "opera.exe" },
                Paths = new string[] { @"\Programs\Opera\opera.exe", @"\Opera\opera.exe" } },
            new Family { Id = "vivaldi", Display = "Vivaldi", ExeName = "vivaldi.exe", ProcessNames = new string[] { "vivaldi.exe" },
                Paths = new string[] { @"\Vivaldi\Application\vivaldi.exe" } },
            new Family { Id = "yandex", Display = "Yandex Browser", ExeName = "browser.exe", ProcessNames = new string[] { "browser.exe" },
                Paths = new string[] { @"\Yandex\YandexBrowser\Application\browser.exe" } },
            new Family { Id = "chromium", Display = "Chromium", ExeName = "chrome.exe", ProcessNames = new string[] { "chrome.exe" },
                Paths = new string[] { @"\Chromium\Application\chrome.exe" } },
            new Family { Id = "thorium", Display = "Thorium", ExeName = "thorium.exe", ProcessNames = new string[] { "thorium.exe" },
                Paths = new string[] { @"\Thorium\Application\thorium.exe" } }
        };

        public static BrowserInfo Detect(string overrideExe, bool includeList)
        {
            if (!string.IsNullOrEmpty(overrideExe))
            {
                if (!File.Exists(overrideExe))
                    return Failure("missing-exe", "Belirtilen tarayıcı bulunamadı: " + overrideExe);
                BrowserInfo manual = Build(overrideExe, "", "manual", null);
                manual.Candidates = includeList ? Installed() : new List<BrowserCandidate>();
                return manual;
            }

            string progId = GetUserChoice();
            string command = GetProgIdCommand(progId);
            if (IsLegacyCommand(command))
            {
                string userProg;
                string userCommand;
                if (GetInteractiveUserCommand(out userProg, out userCommand))
                {
                    progId = userProg;
                    command = userCommand;
                }
            }
            if (!string.IsNullOrEmpty(progId))
            {
                if (!string.IsNullOrEmpty(command))
                {
                    if (IsUnsupportedHandler(command))
                        return Failure("unsupported-handler", "Varsayılan tarayıcı bir kabuk işleyicisi (rundll32/AppX); doğrudan tünellenemez.");
                    string exe = ExtractExe(command);
                    if (!string.IsNullOrEmpty(exe))
                    {
                        if (File.Exists(exe))
                        {
                            BrowserInfo info = Build(exe, progId, "url-association", null);
                            info.Candidates = includeList ? Installed() : new List<BrowserCandidate>();
                            return info;
                        }
                        string recovered = FindAppPath(Path.GetFileName(exe));
                        if (string.IsNullOrEmpty(recovered)) recovered = FindKnownPath(ResolveFamilyByExe(exe));
                        if (!string.IsNullOrEmpty(recovered))
                        {
                            BrowserInfo info = Build(recovered, progId, "url-association-app-path", null);
                            info.Candidates = includeList ? Installed() : new List<BrowserCandidate>();
                            return info;
                        }
                    }
                }
            }

            List<BrowserCandidate> found = Installed();
            if (found.Count == 1)
            {
                BrowserInfo info = Build(found[0].Exe, "", "single-installed", null);
                info.Candidates = found;
                return info;
            }
            if (found.Count == 0)
                return Failure("no-default-browser", "Varsayılan tarayıcı kaydı yok ve kurulu tarayıcı bulunamadı.");
            BrowserInfo failure = Failure("no-default-browser", "Varsayılan tarayıcı seçili değil; Windows Ayarlar → Varsayılan uygulamalar'dan seçin.");
            failure.Candidates = found;
            return failure;
        }

        /// <summary>
        /// A service runs as SYSTEM, so the interactive user's HKCU URL association can look
        /// like Internet Explorer. Prefer a real installed browser instead of leaking the
        /// scope to IE. The GUI still sends the exact default browser when it is open.
        /// </summary>
        public static BrowserInfo PreferredInstalled()
        {
            List<BrowserCandidate> candidates = Installed();
            string[] order = new string[] { "brave", "chrome", "edge", "firefox", "chromium", "opera", "vivaldi" };
            foreach (string familyId in order)
            {
                BrowserCandidate candidate = candidates.Find(delegate(BrowserCandidate c)
                {
                    return string.Equals(c.Family, familyId, StringComparison.OrdinalIgnoreCase);
                });
                if (candidate != null)
                {
                    BrowserInfo info = Build(candidate.Exe, "", "installed-fallback", null);
                    info.Candidates = candidates;
                    return info;
                }
            }
            return null;
        }

        public static List<BrowserCandidate> Installed()
        {            var result = new List<BrowserCandidate>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Family family in Families)
            {
                string exe = FindKnownPath(family);
                if (string.IsNullOrEmpty(exe) || seen.Contains(exe)) continue;
                seen.Add(exe);
                result.Add(new BrowserCandidate { Name = family.Display, Family = family.Id, Exe = exe });
            }

            foreach (RegistryHive hive in new RegistryHive[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                    using (RegistryKey clients = baseKey.OpenSubKey(@"SOFTWARE\Clients\StartMenuInternet"))
                    {
                        if (clients == null) continue;
                        foreach (string name in clients.GetSubKeyNames())
                        {
                            using (RegistryKey commandKey = clients.OpenSubKey(name + @"\shell\open\command"))
                            {
                                if (commandKey == null) continue;
                                string command = Convert.ToString(commandKey.GetValue(""), CultureInfo.InvariantCulture);
                                string exe = ExtractExe(command);
                                if (string.IsNullOrEmpty(exe) || !File.Exists(exe) || seen.Contains(exe)) continue;
                                seen.Add(exe);
                                result.Add(new BrowserCandidate { Name = FriendlyName(exe), Family = ResolveFamilyByExe(exe).Id, Exe = exe });
                            }
                        }
                    }
                }
                catch { }
            }
            return result;
        }

        private static BrowserInfo Failure(string reason, string detail)
        {
            return new BrowserInfo { Ok = false, Reason = reason, Detail = detail };
        }

        private static BrowserInfo Build(string exe, string progId, string source, Family family)
        {
            if (family == null) family = ResolveFamilyByExe(exe);
            string directory = Path.GetDirectoryName(exe);
            string name = FriendlyName(exe);
            if (string.IsNullOrEmpty(name)) name = family.Display;

            var processNames = new List<string>();
            foreach (string process in family.ProcessNames) processNames.Add(process);
            string image = Path.GetFileName(exe);
            if (!processNames.Exists(delegate(string value) { return string.Equals(value, image, StringComparison.OrdinalIgnoreCase); }))
                processNames.Add(image);

            var info = new BrowserInfo();
            info.Ok = true;
            info.Name = name;
            info.Family = family.Id;
            info.Exe = exe;
            info.ProgId = progId ?? "";
            info.Source = source;
            info.ProcessNames = Util.Dedupe(processNames);
            info.PathRegex = directory == null ? "" : "(?i)^" + Util.EscapeRegex(directory) + "\\\\.*$";
            return info;
        }

        private static string FriendlyName(string exe)
        {
            try
            {
                FileVersionInfo version = FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrEmpty(version.FileDescription) && version.FileDescription.Length < 60)
                    return version.FileDescription.Replace("Browser", "").Trim();
                if (!string.IsNullOrEmpty(version.ProductName) && version.ProductName.Length < 60)
                    return version.ProductName.Trim();
            }
            catch { }
            string name = Path.GetFileNameWithoutExtension(exe);
            if (string.Equals(name, "brave", StringComparison.OrdinalIgnoreCase)) return "Brave";
            if (string.Equals(name, "chrome", StringComparison.OrdinalIgnoreCase)) return "Google Chrome";
            if (string.Equals(name, "msedge", StringComparison.OrdinalIgnoreCase)) return "Microsoft Edge";
            if (string.Equals(name, "firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";
            return name;
        }

        private static Family ResolveFamilyByExe(string exe)
        {
            string image = Path.GetFileName(exe ?? "");
            foreach (Family family in Families)
            {
                if (string.Equals(family.ExeName, image, StringComparison.OrdinalIgnoreCase)) return family;
            }
            if (string.Equals(image, "chrome.exe", StringComparison.OrdinalIgnoreCase))
            {
                string lower = (exe ?? "").ToLowerInvariant();
                if (lower.Contains("brave")) return Families[0];
                if (lower.Contains("edge")) return Families[2];
                if (lower.Contains("chromium")) return Families[7];
                if (lower.Contains("thorium")) return Families[8];
            }
            return new Family { Id = "other", Display = Path.GetFileNameWithoutExtension(exe), ExeName = image, Paths = new string[0], ProcessNames = new string[] { image } };
        }

        private static bool IsLegacyCommand(string command)
        {
            if (string.IsNullOrEmpty(command)) return true;
            string lower = command.ToLowerInvariant();
            return lower.Contains("iexplore.exe") || lower.Contains("internet explorer");
        }

        /// <summary>
        /// SYSTEM has its own HKCU (systemprofile). Read the interactive users' UserChoice
        /// hives so the service does not silently fall back to Internet Explorer.
        /// </summary>
        private static bool GetInteractiveUserCommand(out string progId, out string command)
        {
            progId = "";
            command = "";
            try
            {
                foreach (string sid in Registry.Users.GetSubKeyNames())
                {
                    if (string.IsNullOrEmpty(sid) || sid.StartsWith(".", StringComparison.Ordinal)) continue;
                    foreach (string protocol in new string[] { "https", "http" })
                    {
                        try
                        {
                            using (RegistryKey choice = Registry.Users.OpenSubKey(
                                sid + @"\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\" +
                                protocol + @"\UserChoice"))
                            {
                                if (choice == null) continue;
                                string candidate = Convert.ToString(choice.GetValue("ProgId"), CultureInfo.InvariantCulture);
                                if (string.IsNullOrEmpty(candidate)) continue;
                                using (RegistryKey key = Registry.Users.OpenSubKey(
                                    sid + @"\Software\Classes\" + candidate + @"\shell\open\command"))
                                {
                                    if (key == null) continue;
                                    string value = Convert.ToString(key.GetValue(""), CultureInfo.InvariantCulture);
                                    if (string.IsNullOrEmpty(value) || IsUnsupportedHandler(value) ||
                                        IsLegacyCommand(value)) continue;
                                    string exe = ExtractExe(value);
                                    if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) continue;
                                    progId = candidate;
                                    command = value;
                                    return true;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return false;
        }

        private static string GetUserChoice()
        {
            foreach (string protocol in new string[] { "https", "http" })
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                        @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\" + protocol + @"\UserChoice"))
                    {
                        if (key == null) continue;
                        string value = Convert.ToString(key.GetValue("ProgId"), CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(value)) return value;
                    }
                }
                catch { }
            }
            return "";
        }

        private static string GetProgIdCommand(string progId)
        {
            if (string.IsNullOrEmpty(progId)) return "";
            foreach (RegistryHive hive in new RegistryHive[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                foreach (RegistryView view in new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                        using (RegistryKey key = baseKey.OpenSubKey(@"Software\Classes\" + progId + @"\shell\open\command"))
                        {
                            if (key != null)
                            {
                                string command = Convert.ToString(key.GetValue(""), CultureInfo.InvariantCulture);
                                if (!string.IsNullOrEmpty(command)) return command;
                            }
                        }
                    }
                    catch { }
                }
            }
            return "";
        }

        private static bool IsUnsupportedHandler(string command)
        {
            string lower = command.ToLowerInvariant();
            return lower.Contains("rundll32") || lower.Contains("dllhost") || lower.Contains("applicationframehost") ||
                   lower.Contains("launchwinapp") || lower.Contains("appx") || lower.Contains("shell32");
        }

        public static string ExtractExe(string command)
        {
            if (string.IsNullOrEmpty(command)) return "";
            string trimmed = command.Trim();
            if (trimmed.StartsWith("\""))
            {
                int end = trimmed.IndexOf('"', 1);
                if (end > 1) return Environment.ExpandEnvironmentVariables(trimmed.Substring(1, end - 1));
            }
            int exeEnd = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeEnd > 0)
            {
                string candidate = trimmed.Substring(0, exeEnd + 4).Trim();
                // An unquoted command line may still contain a path with spaces; the
                // first ".exe" is the reliable end marker, so do not split on spaces.
                if (candidate.StartsWith("cmd ", StringComparison.OrdinalIgnoreCase) ||
                    candidate.StartsWith("start ", StringComparison.OrdinalIgnoreCase))
                {
                    int space = candidate.IndexOf(' ');
                    if (space > 0) candidate = candidate.Substring(space + 1).Trim();
                }
                return Environment.ExpandEnvironmentVariables(candidate.Trim('"'));
            }
            return "";
        }

        private static string FindAppPath(string imageName)
        {
            if (string.IsNullOrEmpty(imageName)) return "";
            foreach (RegistryHive hive in new RegistryHive[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                    using (RegistryKey key = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + imageName))
                    {
                        if (key == null) continue;
                        string value = Convert.ToString(key.GetValue(""), CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(value) && File.Exists(value)) return value;
                    }
                }
                catch { }
            }
            return "";
        }

        private static string FindKnownPath(Family family)
        {
            string[] roots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };
            foreach (string root in roots)
            {
                foreach (string suffix in family.Paths)
                {
                    string path = root + suffix;
                    if (File.Exists(path)) return path;
                }
            }
            string appPath = FindAppPath(family.ExeName);
            if (!string.IsNullOrEmpty(appPath))
            {
                string path = Path.GetDirectoryName(appPath);
                if (!string.IsNullOrEmpty(path) && string.Equals(Path.GetFileName(appPath), family.ExeName, StringComparison.OrdinalIgnoreCase))
                    return appPath;
            }
            return "";
        }

        public static bool TryCopyIcon(string exe, string destination)
        {
            try
            {
                using (System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(exe))
                {
                    if (icon == null) return false;
                    using (System.Drawing.Bitmap bitmap = icon.ToBitmap())
                    {
                        bitmap.Save(destination, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                return true;
            }
            catch { return false; }
        }
    }
}
