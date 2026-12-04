using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using NestOfNET.Engine;

namespace NestOfNET
{
    internal sealed class EndpointInfo
    {
        public string Address = "";
        public int Port;
        public int Ms = -1;
    }

    internal sealed class TunInfo
    {
        public bool Present;
        public string Status = "Down";
        public long Rx;
        public long Tx;
    }

    internal sealed class DnsInfo
    {
        public bool Ok;
        public int Ms = -1;
        public string Detail = "";
    }

    internal sealed class LatencyInfo
    {
        public bool Ok;
        public int Ms = -1;
        public List<int> Samples = new List<int>();
    }

    internal sealed class ProviderInfo
    {
        public string Ip = "";
        public string Asn = "";
        public string Name = "";
        public string Country = "";
        public string Org = "";
    }

    internal sealed class TrafficInfo
    {
        public long Rx;
        public long Tx;
        public long RxBps;
        public long TxBps;
        public long TodayRx;
        public long TodayTx;
    }

    internal sealed class ScopeProfileView
    {
        public string Id = "";
        public string Name = "";
        public string Kind = "";
        public bool Enabled;
        public string Exe = "";
        public string Family = "";
        public int ProcessCount;
        public int DomainCount;
        public string Summary = "";
    }

    internal sealed class BrowserInfoView
    {
        public bool Ok;
        public string Name = "";
        public string Family = "";
        public string Exe = "";
        public string Detail = "";
        public string PathRegex = "";
        public List<string> ProcessNames = new List<string>();

        public static BrowserInfoView From(JsonObject json)
        {
            var view = new BrowserInfoView();
            if (json == null) return view;
            view.Ok = json.GetBool("ok", false);
            view.Name = json.GetString("name", "");
            view.Family = json.GetString("family", "");
            view.Exe = json.GetString("exe", "");
            view.Detail = json.GetString("detail", json.GetString("reason", ""));
            view.PathRegex = json.GetString("pathRegex", "");
            view.ProcessNames = json.GetStrings("processNames");
            return view;
        }
    }

    internal sealed class HostInfo
    {
        public bool Running;
        public int Pid;
        public long Uptime;
        public int ControlPort;
    }

    internal sealed class EventItem
    {
        public int Seq;
        public string Time = "";
        public string Kind = "";
        public string Text = "";
    }

    internal sealed class TopAppInfo
    {
        public string Name = "";
        public long Rx;
        public long Tx;
    }

    internal sealed class Snapshot
    {
        public JsonObject Raw;
        public bool Installed;
        public bool Running;
        public bool Healthy;
        public string State = "not_installed";
        public string Mode = "auto";
        public string ModeLabel = "Otomatik";
        public bool AutoMode = true;
        public bool AutoConnect = true;
        public bool AutoFallback = true;
        public bool KillSwitch = true;
        public bool LanAccess;
        public bool LeakArmed;
        public int LeakRules;
        public bool ServiceInstalled;
        public bool ServiceRunning;
        public EndpointInfo Endpoint;
        public int FragPort;
        public TunInfo Tun = new TunInfo();
        public DnsInfo Dns = new DnsInfo();
        public LatencyInfo Latency = new LatencyInfo();
        public string PublicIp = "";
        public string LanAddress = "";
        public ProviderInfo Provider;
        public TrafficInfo Traffic = new TrafficInfo();
        public List<ScopeProfileView> Profiles = new List<ScopeProfileView>();
        public bool AllApps;
        public BrowserInfoView Browser = new BrowserInfoView();
        public HostInfo Host = new HostInfo();
        public List<TopAppInfo> TopApps = new List<TopAppInfo>();
        public string LastError = "";
        public string UpdatedAt = "";
        public int Repairs;
        public string HealStatus = "";

        public bool Connected { get { return Running && State == "connected"; } }

        public static Snapshot From(JsonObject json)
        {
            var snapshot = new Snapshot();
            snapshot.Raw = json;
            if (json == null) return snapshot;
            snapshot.Installed = json.GetBool("installed", false);
            snapshot.Running = json.GetBool("running", false);
            snapshot.Healthy = json.GetBool("healthy", false);
            snapshot.State = json.GetString("state", snapshot.Installed ? "disconnected" : "not_installed");
            snapshot.Mode = json.GetString("mode", "auto");
            snapshot.ModeLabel = json.GetString("modeLabel", "Otomatik");
            snapshot.AutoMode = json.GetBool("autoMode", true);
            snapshot.FragPort = json.GetInt("fragPort", 0);
            snapshot.PublicIp = json.GetString("publicIp", "");
            snapshot.LastError = json.GetString("lastError", "");
            snapshot.UpdatedAt = json.GetString("updatedAt", "");

            JsonObject endpoint = json.GetObject("endpoint");
            if (endpoint != null)
            {
                snapshot.Endpoint = new EndpointInfo
                {
                    Address = endpoint.GetString("address", ""),
                    Port = endpoint.GetInt("port", 0),
                    Ms = endpoint.GetInt("ms", -1)
                };
            }

            JsonObject tun = json.GetObject("tun");
            if (tun != null)
            {
                snapshot.Tun = new TunInfo
                {
                    Present = tun.GetBool("present", false),
                    Status = tun.GetString("status", "Down"),
                    Rx = tun.GetLong("rxBytes", 0),
                    Tx = tun.GetLong("txBytes", 0)
                };
            }

            JsonObject dns = json.GetObject("dns");
            if (dns != null)
            {
                snapshot.Dns = new DnsInfo
                {
                    Ok = dns.GetBool("ok", false),
                    Ms = dns.GetInt("ms", -1),
                    Detail = dns.GetString("detail", "")
                };
            }

            JsonObject latency = json.GetObject("latency");
            if (latency != null)
            {
                snapshot.Latency = new LatencyInfo
                {
                    Ok = latency.GetBool("ok", false),
                    Ms = latency.GetInt("ms", -1),
                    Samples = latency.GetInts("samples")
                };
            }

            JsonObject provider = json.GetObject("provider");
            if (provider != null)
            {
                snapshot.Provider = new ProviderInfo
                {
                    Ip = provider.GetString("ip", ""),
                    Asn = provider.GetString("asn", ""),
                    Name = provider.GetString("name", ""),
                    Country = provider.GetString("country", ""),
                    Org = provider.GetString("org", "")
                };
            }

            JsonObject traffic = json.GetObject("traffic");
            if (traffic != null)
            {
                snapshot.Traffic = new TrafficInfo
                {
                    Rx = traffic.GetLong("rx", 0),
                    Tx = traffic.GetLong("tx", 0),
                    RxBps = traffic.GetLong("rxBps", 0),
                    TxBps = traffic.GetLong("txBps", 0),
                    TodayRx = traffic.GetLong("todayRx", 0),
                    TodayTx = traffic.GetLong("todayTx", 0)
                };
            }

            JsonObject scope = json.GetObject("scope");
            if (scope != null)
            {
                snapshot.AllApps = scope.GetBool("allApps", false);
                foreach (object item in scope.GetArray("profiles"))
                {
                    JsonObject profile = item as JsonObject;
                    if (profile == null) continue;
                    snapshot.Profiles.Add(new ScopeProfileView
                    {
                        Id = profile.GetString("id", ""),
                        Name = profile.GetString("name", ""),
                        Kind = profile.GetString("kind", ""),
                        Enabled = profile.GetBool("enabled", false),
                        Exe = profile.GetString("exe", ""),
                        Family = profile.GetString("family", ""),
                        ProcessCount = profile.GetInt("processCount", 0),
                        DomainCount = profile.GetInt("domainCount", 0),
                        Summary = profile.GetString("summary", "")
                    });
                }
                snapshot.Browser = BrowserInfoView.From(scope.GetObject("browser"));
            }

            JsonObject host = json.GetObject("host");
            if (host != null)
            {
                snapshot.Host = new HostInfo
                {
                    Running = host.GetBool("running", false),
                    Pid = host.GetInt("pid", 0),
                    Uptime = host.GetLong("uptimeSec", 0),
                    ControlPort = host.GetInt("controlPort", 0)
                };
                snapshot.LanAddress = host.GetString("lanAddress", "");
            }

            JsonObject heal = json.GetObject("heal");
            if (heal != null)
            {
                snapshot.Repairs = heal.GetInt("repairs", 0);
                snapshot.HealStatus = heal.GetString("status", "");
            }

            foreach (object item in json.GetArray("topApps"))
            {
                JsonObject app = item as JsonObject;
                if (app == null) continue;
                snapshot.TopApps.Add(new TopAppInfo
                {
                    Name = app.GetString("name", ""),
                    Rx = app.GetLong("rx", 0),
                    Tx = app.GetLong("tx", 0)
                });
            }

            JsonObject engine = json.GetObject("engine");
            if (engine != null)
            {
                snapshot.AutoConnect = engine.GetBool("autoConnect", true);
                snapshot.AutoFallback = engine.GetBool("autoFallback", true);
                snapshot.KillSwitch = engine.GetBool("killSwitch", true);
                snapshot.LanAccess = engine.GetBool("lanAccess", false);
            }
            JsonObject leak = json.GetObject("leakGuard");
            if (leak != null)
            {
                snapshot.LeakArmed = leak.GetBool("armed", false);
                snapshot.LeakRules = leak.GetInt("rules", 0);
            }
            JsonObject service = json.GetObject("service");
            if (service != null)
            {
                snapshot.ServiceInstalled = service.GetBool("installed", false);
                snapshot.ServiceRunning = service.GetBool("running", false);
            }
            return snapshot;
        }

        public JsonObject Turnaround(JsonObject raw)
        {
            return raw;
        }
    }

    internal sealed class ScopeModel
    {
        public JsonObject Raw;

        public bool AllApps { get { return Raw.GetBool("allApps", false); } }
        public string Mode { get { return Raw.GetString("mode", "auto"); } }

        public List<ScopeProfileView> Profiles()
        {
            var list = new List<ScopeProfileView>();
            foreach (object item in Raw.GetArray("profiles"))
            {
                JsonObject profile = item as JsonObject;
                if (profile == null) continue;
                list.Add(new ScopeProfileView
                {
                    Id = profile.GetString("id", ""),
                    Name = profile.GetString("name", ""),
                    Kind = profile.GetString("kind", ""),
                    Enabled = profile.GetBool("enabled", false),
                    Exe = profile.GetString("exe", ""),
                    Family = profile.GetString("family", ""),
                    ProcessCount = profile.GetArray("processNames").Count,
                    DomainCount = profile.GetArray("domainSuffixes").Count,
                    Summary = profile.GetArray("domainSuffixes").Count > 0
                        ? profile.GetArray("processNames").Count + " süreç · " + profile.GetArray("domainSuffixes").Count + " alan adı"
                        : profile.GetArray("processNames").Count + " süreç"
                });
            }
            return list;
        }

        public static ScopeModel LoadOrCreate(Snapshot snapshot, BrowserInfoView browser)
        {
            JsonObject raw = Json.ReadFile(GuiPaths.ScopeLocalPath);
            if (raw != null && raw.GetArray("profiles").Count > 0)
            {
                var model = new ScopeModel { Raw = raw };
                if (browser != null && browser.Ok) model.ApplyBrowser(browser);
                return model;
            }
            return Default(snapshot, browser);
        }

        public static ScopeModel FromJson(JsonObject raw)
        {
            if (raw == null) return null;
            return new ScopeModel { Raw = raw };
        }

        public static ScopeModel Default(Snapshot snapshot, BrowserInfoView browser)
        {
            var raw = new JsonObject();
            raw["version"] = 1;
            raw["mode"] = "auto";
            raw["allApps"] = false;

            var discord = new JsonObject();
            discord["id"] = "discord";
            discord["kind"] = "builtin";
            discord["name"] = "Discord";
            discord["enabled"] = true;
            discord["processNames"] = new object[] { "Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe", "DiscordDevelopment.exe", "Update.exe" };
            discord["pathRegexes"] = new object[] { @"(?i).*[\\/]Discord[\\/].*" };
            discord["domainSuffixes"] = new object[]
            {
                "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media",
                "discordstatus.com", "discord.co", "discordapp.io", "discordsays.com", "discordmerch.com"
            };

            var browserJson = new JsonObject();
            browserJson["id"] = "browser";
            browserJson["kind"] = "browser";
            browserJson["name"] = browser != null && browser.Ok ? browser.Name : "Tarayıcı";
            browserJson["enabled"] = true;
            if (browser != null && browser.Ok)
            {
                browserJson["exe"] = browser.Exe;
                browserJson["family"] = browser.Family;
                browserJson["processNames"] = new object[] { System.IO.Path.GetFileName(browser.Exe) };
                browserJson["pathRegexes"] = new object[] { browser.PathRegex };
            }
            else
            {
                browserJson["processNames"] = new object[0];
                browserJson["pathRegexes"] = new object[0];
            }
            browserJson["domainSuffixes"] = new object[0];

            raw["profiles"] = new object[] { discord, browserJson };
            var advanced = new JsonObject();
            advanced["mtu"] = 1400;
            advanced["tunAddress"] = "172.19.0.1/30";
            advanced["keepalive"] = 25;
            raw["advanced"] = advanced;
            return new ScopeModel { Raw = raw };
        }

        public void SetEnabled(string id, bool enabled)
        {
            foreach (object item in Raw.GetArray("profiles"))
            {
                JsonObject profile = item as JsonObject;
                if (profile != null && profile.GetString("id", "") == id) profile["enabled"] = enabled;
            }
        }

        public void SetAllApps(bool value) { Raw["allApps"] = value; }

        public void SetMode(string mode) { Raw["mode"] = mode; }

        public void ApplyBrowser(BrowserInfoView browser)
        {
            if (browser == null || !browser.Ok) return;
            JsonObject profile = Find("browser");
            if (profile == null)
            {
                profile = new JsonObject();
                profile["id"] = "browser";
                profile["kind"] = "browser";
                profile["enabled"] = true;
                profile["domainSuffixes"] = new object[0];
                AddProfile(profile);
            }
            profile["name"] = browser.Name;
            profile["exe"] = browser.Exe;
            profile["family"] = browser.Family;
            profile["processNames"] = browser.ProcessNames.Count > 0
                ? (object[])ToObjects(browser.ProcessNames)
                : new object[] { System.IO.Path.GetFileName(browser.Exe) };
            profile["pathRegexes"] = new object[] { browser.PathRegex };
        }

        public JsonObject Find(string id)
        {
            foreach (object item in Raw.GetArray("profiles"))
            {
                JsonObject profile = item as JsonObject;
                if (profile != null && profile.GetString("id", "") == id) return profile;
            }
            return null;
        }

        private void AddProfile(JsonObject profile)
        {
            var list = new List<object>();
            foreach (object item in Raw.GetArray("profiles")) list.Add(item);
            list.Add(profile);
            Raw["profiles"] = list;
        }

        public ScopeProfileView AddApp(string exe, string name)
        {
            string id = "app:" + Hash(exe.ToLowerInvariant()).Substring(0, 8);
            if (Find(id) != null) return null;
            var profile = new JsonObject();
            profile["id"] = id;
            profile["kind"] = "custom";
            profile["name"] = string.IsNullOrEmpty(name) ? System.IO.Path.GetFileNameWithoutExtension(exe) : name;
            profile["enabled"] = true;
            profile["exe"] = exe;
            profile["processNames"] = new object[] { System.IO.Path.GetFileName(exe) };
            profile["pathRegexes"] = new object[0];
            profile["domainSuffixes"] = new object[0];
            AddProfile(profile);
            return new ScopeProfileView
            {
                Id = id,
                Kind = "custom",
                Name = profile.GetString("name", ""),
                Enabled = true,
                Exe = exe,
                ProcessCount = 1
            };
        }

        public void RemoveApp(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "discord" || id == "browser") return;
            var list = new List<object>();
            foreach (object item in Raw.GetArray("profiles"))
            {
                JsonObject profile = item as JsonObject;
                if (profile == null) continue;
                if (profile.GetString("id", "") == id) continue;
                list.Add(item);
            }
            Raw["profiles"] = list;
        }

        public JsonObject ToJson()
        {
            string text = Json.Serialize(Raw, false);
            return Json.ParseObject(text);
        }

        public void SaveLocal()
        {
            try { Json.WriteFile(GuiPaths.ScopeLocalPath, Raw); } catch { }
        }

        public string Summary()
        {
            int processes = 0;
            int domains = 0;
            foreach (object item in Raw.GetArray("profiles"))
            {
                JsonObject profile = item as JsonObject;
                if (profile == null || !profile.GetBool("enabled", false)) continue;
                processes += profile.GetArray("processNames").Count;
                domains += profile.GetArray("domainSuffixes").Count;
            }
            return processes + " süreç · " + domains + " alan adı";
        }

        private static object[] ToObjects(IEnumerable<string> values)
        {
            var list = new List<object>();
            foreach (string value in values) list.Add(value);
            return list.ToArray();
        }

        private static string Hash(string value)
        {
            using (var sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(value));
                var builder = new StringBuilder();
                foreach (byte b in hash) builder.Append(b.ToString("x2"));
                return builder.ToString();
            }
        }
    }
}
