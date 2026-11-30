using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace NestOfNET.Engine
{
    internal sealed class ScopeProfile
    {
        public string Id = "";
        public string Kind = "custom";
        public string Name = "";
        public string Exe = "";
        public string Family = "";
        public bool Enabled = true;
        public List<string> ProcessNames = new List<string>();
        public List<string> PathRegexes = new List<string>();
        public List<string> DomainSuffixes = new List<string>();

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["id"] = Id;
            json["kind"] = Kind;
            json["name"] = Name;
            json["enabled"] = Enabled;
            if (!string.IsNullOrEmpty(Exe)) json["exe"] = Exe;
            if (!string.IsNullOrEmpty(Family)) json["family"] = Family;
            json["processNames"] = Util.ToObjectArray(ProcessNames);
            json["pathRegexes"] = Util.ToObjectArray(PathRegexes);
            json["domainSuffixes"] = Util.ToObjectArray(DomainSuffixes);
            return json;
        }

        public static ScopeProfile FromJson(JsonObject json)
        {
            if (json == null) return null;
            var profile = new ScopeProfile();
            profile.Id = json.GetString("id", "");
            profile.Kind = json.GetString("kind", "custom");
            profile.Name = json.GetString("name", "Uygulama");
            profile.Exe = json.GetString("exe", "");
            profile.Family = json.GetString("family", "");
            profile.Enabled = json.GetBool("enabled", true);
            profile.ProcessNames = json.GetStrings("processNames");
            profile.PathRegexes = json.GetStrings("pathRegexes");
            profile.DomainSuffixes = json.GetStrings("domainSuffixes");
            if (string.IsNullOrEmpty(profile.Id)) return null;
            return profile;
        }

        public string Summary()
        {
            int processes = ProcessNames.Count;
            int domains = DomainSuffixes.Count;
            if (domains > 0)
                return processes.ToString() + " süreç · " + domains.ToString() + " alan adı";
            return processes.ToString() + " süreç";
        }
    }

    internal sealed class ScopeConfig
    {
        public int Version = 1;
        public string Mode = "auto";
        public bool AllApps;
        public List<ScopeProfile> Profiles = new List<ScopeProfile>();
        public int Mtu = 1400;
        public string TunAddress = "172.19.0.1/30";
        public int Keepalive = 25;

        public static ScopeConfig Default()
        {
            var scope = new ScopeConfig();
            scope.Profiles.Add(DiscordProfile());
            scope.Profiles.Add(new ScopeProfile
            {
                Id = "browser",
                Kind = "browser",
                Name = "Tarayıcı",
                Enabled = true
            });
            return scope;
        }

        public static ScopeProfile DiscordProfile()
        {
            var profile = new ScopeProfile();
            profile.Id = "discord";
            profile.Kind = "builtin";
            profile.Name = "Discord";
            profile.Enabled = true;
            profile.ProcessNames = new List<string>(new string[]
            {
                "Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe", "DiscordDevelopment.exe", "Update.exe"
            });
            profile.PathRegexes = new List<string>(new string[] { @"(?i).*[\\/]Discord[\\/].*" });
            profile.DomainSuffixes = new List<string>(new string[]
            {
                "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media",
                "discordstatus.com", "discord.co", "discordapp.io", "discordsays.com", "discordmerch.com"
            });
            return profile;
        }

        public static ScopeConfig Load()
        {
            ScopeConfig scope = null;
            try
            {
                JsonObject json = Json.ReadFile(Paths.ScopePath);
                if (json != null) scope = FromJson(json);
            }
            catch { }
            if (scope == null) scope = Default();
            scope.Validate();
            return scope;
        }

        public static ScopeConfig FromJson(JsonObject json)
        {
            if (json == null) return null;
            var scope = new ScopeConfig();
            scope.Version = json.GetInt("version", 1);
            scope.Mode = json.GetString("mode", "auto");
            scope.AllApps = json.GetBool("allApps", false);
            JsonObject advanced = json.GetObject("advanced");
            if (advanced != null)
            {
                scope.Mtu = advanced.GetInt("mtu", 1400);
                scope.TunAddress = advanced.GetString("tunAddress", "172.19.0.1/30");
                scope.Keepalive = advanced.GetInt("keepalive", 25);
            }
            foreach (object item in json.GetArray("profiles"))
            {
                ScopeProfile profile = ScopeProfile.FromJson(item as JsonObject);
                if (profile != null) scope.Profiles.Add(profile);
            }
            if (scope.Profiles.Count == 0) scope.Profiles.Add(DiscordProfile());
            return scope;
        }

        public JsonObject ToJson()
        {
            var json = new JsonObject();
            json["version"] = 1;
            json["mode"] = Mode;
            json["allApps"] = AllApps;
            var profiles = new List<object>();
            foreach (ScopeProfile profile in Profiles) profiles.Add(profile.ToJson());
            json["profiles"] = profiles;
            var advanced = new JsonObject();
            advanced["mtu"] = Mtu;
            advanced["tunAddress"] = TunAddress;
            advanced["keepalive"] = Keepalive;
            json["advanced"] = advanced;
            return json;
        }

        public void Save()
        {
            Validate();
            Json.WriteFile(Paths.ScopePath, ToJson());
        }

        public void Validate()
        {
            if (Version < 1) Version = 1;
            if (Mode != "warp" && Mode != "dpi" && Mode != "auto") Mode = "auto";
            if (Mtu < 1280 || Mtu > 1500) Mtu = 1400;
            if (Keepalive < 10 || Keepalive > 120) Keepalive = 25;
            if (string.IsNullOrEmpty(TunAddress) || !TunAddress.Contains("/")) TunAddress = "172.19.0.1/30";

            var clean = new List<ScopeProfile>();
            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ScopeProfile profile in Profiles)
            {
                if (profile == null || string.IsNullOrEmpty(profile.Id) || seenIds.Contains(profile.Id)) continue;
                seenIds.Add(profile.Id);
                profile.ProcessNames = CleanProcessNames(profile.ProcessNames);
                profile.DomainSuffixes = CleanDomains(profile.DomainSuffixes);

                if (profile.Kind == "builtin")
                {
                    // Built-in rules are fixed so a hand-edited file cannot inject regex syntax.
                    if (profile.Id == "discord")
                    {
                        ScopeProfile canonical = DiscordProfile();
                        profile.Name = canonical.Name;
                        profile.ProcessNames = canonical.ProcessNames;
                        profile.PathRegexes = canonical.PathRegexes;
                        profile.DomainSuffixes = canonical.DomainSuffixes;
                    }
                }
                else
                {
                    if (string.IsNullOrEmpty(profile.Exe) && profile.Id != "browser")
                    {
                        continue;
                    }
                    if (!string.IsNullOrEmpty(profile.Exe))
                    {
                        profile.PathRegexes = new List<string>();
                        string directory = Path.GetDirectoryName(profile.Exe);
                        if (!string.IsNullOrEmpty(directory))
                            profile.PathRegexes.Add("(?i)^" + Util.EscapeRegex(directory) + "\\\\.*$");
                        string image = Path.GetFileName(profile.Exe);
                        if (!string.IsNullOrEmpty(image))
                        {
                            profile.ProcessNames = Util.Dedupe(new string[] { image });
                        }
                    }
                }
                clean.Add(profile);
            }

            bool hasDiscord = clean.Exists(delegate(ScopeProfile p) { return p.Id == "discord"; });
            if (!hasDiscord) clean.Insert(0, DiscordProfile());
            bool hasBrowser = clean.Exists(delegate(ScopeProfile p) { return p.Id == "browser"; });
            if (!hasBrowser) clean.Add(new ScopeProfile { Id = "browser", Kind = "browser", Name = "Tarayıcı", Enabled = true });
            Profiles = clean;
        }

        private static List<string> CleanProcessNames(IEnumerable<string> values)
        {
            var result = new List<string>();
            foreach (string value in Util.Dedupe(values))
            {
                if (value.Length > 260) continue;
                if (!value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                bool valid = true;
                foreach (char c in value)
                {
                    if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' || c == ' ') continue;
                    valid = false;
                    break;
                }
                if (valid) result.Add(value);
            }
            return result;
        }

        private static List<string> CleanDomains(IEnumerable<string> values)
        {
            var result = new List<string>();
            foreach (string value in Util.Dedupe(values))
            {
                string domain = value.Trim().TrimStart('.').ToLowerInvariant();
                if (domain.Length == 0 || domain.Length > 253) continue;
                if (!Regex.IsMatch(domain, @"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$")) continue;
                result.Add(domain);
            }
            return result;
        }

        public ScopeProfile BrowserProfile()
        {
            return Profiles.Find(delegate(ScopeProfile p) { return p.Id == "browser"; });
        }

        public void ApplyBrowser(BrowserInfo browser)
        {
            ScopeProfile profile = BrowserProfile();
            if (profile == null)
            {
                profile = new ScopeProfile { Id = "browser", Kind = "browser", Name = "Tarayıcı", Enabled = true };
                Profiles.Add(profile);
            }
            if (browser != null && browser.Ok)
            {
                profile.Name = browser.Name;
                profile.Family = browser.Family;
                profile.Exe = browser.Exe;
                profile.ProcessNames = new List<string>(browser.ProcessNames);
                profile.PathRegexes = string.IsNullOrEmpty(browser.PathRegex) ? new List<string>() : new List<string>(new string[] { browser.PathRegex });
            }
        }

        public ScopeProfile AddApp(string exe, string displayName)
        {
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
            string key = Util.Sha1Hex(exe.ToLowerInvariant()).Substring(0, 8);
            string id = "app:" + key;
            ScopeProfile existing = Profiles.Find(delegate(ScopeProfile p) { return p.Id == id; });
            if (existing != null) return existing;

            var profile = new ScopeProfile();
            profile.Id = id;
            profile.Kind = "custom";
            profile.Name = string.IsNullOrEmpty(displayName) ? Path.GetFileNameWithoutExtension(exe) : displayName;
            profile.Exe = exe;
            profile.Enabled = true;
            profile.ProcessNames = new List<string>(new string[] { Path.GetFileName(exe) });
            string directory = Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(directory))
                profile.PathRegexes.Add("(?i)^" + Util.EscapeRegex(directory) + "\\\\.*$");
            Profiles.Add(profile);
            return profile;
        }

        public bool RemoveApp(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "discord" || id == "browser") return false;
            int removed = Profiles.RemoveAll(delegate(ScopeProfile p) { return p.Id == id; });
            return removed > 0;
        }

        public List<string> EnabledProcessNames(bool includeEngine)
        {
            var names = new List<string>();
            foreach (ScopeProfile profile in Profiles)
            {
                if (!profile.Enabled) continue;
                names.AddRange(profile.ProcessNames);
            }
            if (includeEngine) names.Add(AppInfo.EngineFile);
            return Util.Dedupe(names);
        }

        public List<string> EnabledPathRegexes()
        {
            var result = new List<string>();
            foreach (ScopeProfile profile in Profiles)
            {
                if (!profile.Enabled) continue;
                result.AddRange(profile.PathRegexes);
            }
            return Util.Dedupe(result);
        }

        public List<string> EnabledDomains()
        {
            var result = new List<string>();
            foreach (ScopeProfile profile in Profiles)
            {
                if (!profile.Enabled) continue;
                result.AddRange(profile.DomainSuffixes);
            }
            return Util.Dedupe(result);
        }

        public List<ScopeProfile> EnabledProfiles()
        {
            return Profiles.FindAll(delegate(ScopeProfile p) { return p.Enabled; });
        }
    }
}
