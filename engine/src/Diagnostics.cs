using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace NestOfNET.Engine
{
    internal static class Diagnostics
    {
        public static JsonObject Run(TunnelRuntime runtime, ScopeConfig scope, BrowserInfo browser)
        {
            var checks = new List<object>();
            bool running = runtime != null && runtime.Running;
            int proxyPort = 0;
            if (running) proxyPort = runtime.IsWarp ? runtime.DiagPort : runtime.FragPort;

            Add(checks, "installed", "Kurulum", SystemAccess.TaskExists(AppInfo.TaskHost) && System.IO.File.Exists(Paths.SingBoxPath),
                "NestOfNETHost görevi ve sing-box", 0);
            Add(checks, "tun", "TUN adaptörü", Network.TunPresent(AppInfo.TunName),
                Network.TunPresent(AppInfo.TunName) ? AppInfo.TunName + " · Up" : "adaptör yok", 0);

            bool singBox = false, frag = false;
            if (runtime != null)
            {
                singBox = runtime.SingBox != null && !runtime.SingBox.HasExited;
                frag = runtime.Frag != null && !runtime.Frag.HasExited;
            }
            Add(checks, "processes", "Motor süreçleri", singBox && (runtime.IsWarp || frag),
                "sing-box=" + (singBox ? "açık" : "kapalı") + " · parçalayıcı=" + (frag ? "açık" : "kapalı"), 0);

            var dns = new JsonObject();
            int dnsMs = -1;
            string dnsDetail = "";
            bool dnsOk = false;
            try
            {
                if (running && proxyPort > 0)
                {
                    WebResult probe = Web.GetViaProxyBounded("https://discord.com/api/v9/gateway", proxyPort, 9);
                    dnsOk = probe.Ok;
                    dnsMs = (int)probe.Ms;
                    dnsDetail = probe.Ok ? "tünel içi DoH · " + probe.Ms + " ms" : probe.Error;
                }
                else
                {
                    IPAddress[] addresses = Dns.GetHostAddresses("discord.com");
                    bool poisoned = false;
                    foreach (IPAddress address in addresses)
                        if (address.ToString() == "195.175.254.2") poisoned = true;
                    dnsOk = addresses.Length > 0 && !poisoned;
                    dnsDetail = addresses.Length == 0 ? "cevap yok" : (poisoned ? "ISS blok IP'si (zehirlenmiş)" : addresses[0].ToString());
                }
            }
            catch (Exception ex) { dnsDetail = ex.Message; }
            Add(checks, "dns", "DNS", dnsOk, dnsDetail, dnsMs);

            int apiMs = -1;
            bool apiOk = false;
            if (running && proxyPort > 0)
            {
                WebResult api = Web.GetViaProxyBounded("https://discord.com/api/v9/gateway", proxyPort, 9);
                apiOk = api.Ok && api.Body.IndexOf("gateway", StringComparison.OrdinalIgnoreCase) >= 0;
                apiMs = (int)api.Ms;
            }
            else
            {
                apiMs = Web.DiscordLatency(8);
                apiOk = apiMs > 0;
            }
            Add(checks, "discord", "Discord API", apiOk, apiOk ? apiMs + " ms" : "yanıt yok", apiMs);

            string publicIp = "";
            JsonObject provider = null;
            if (running && proxyPort > 0)
            {
                provider = Web.GetProviderViaProxy(proxyPort, 10);
                if (provider != null) publicIp = provider.GetString("ip", "");
            }
            else
            {
                provider = Web.GetProvider(10);
                if (provider != null) publicIp = provider.GetString("ip", "");
            }
            Add(checks, "publicIp", "Çıkış IP", !string.IsNullOrEmpty(publicIp),
                string.IsNullOrEmpty(publicIp) ? "okunamadı" : publicIp, 0);

            JsonObject stun = Network.StunTest("stun.cloudflare.com", 3478, 4000);
            Add(checks, "udp", "UDP (STUN)", stun.GetBool("ok", false), stun.GetString("detail", ""), stun.GetInt("ms", -1));

            WarpAccount account = WarpAccount.Load();
            Add(checks, "account", "WARP hesabı", account != null,
                account == null ? "yok (DPI modu çalışabilir)" : account.AddressV4, 0);

            Add(checks, "browser", "Varsayılan tarayıcı", browser != null && browser.Ok,
                browser == null ? "tespit yok" : (browser.Ok ? browser.Name + " · " + browser.Exe : browser.Detail), 0);

            bool oldApps = SystemAccess.TaskExists("DiscordOnlyTunnel") || SystemAccess.TaskExists("NetCordTunnel");
            Add(checks, "oldapps", "Eski uygulamalar", true,
                oldApps ? "WarpCord/NetCord kalıntısı var (devralınabilir)" : "yok", 0);

            Add(checks, "ipv6", "IPv6", true,
                Network.HasIpv6() ? "kullanılabilir (WARP uçları IPv6 deneyecek)" : "kapalı (WARP yalnız IPv4)", 0);

            int passed = 0;
            foreach (object item in checks)
            {
                JsonObject check = item as JsonObject;
                if (check != null && check.GetBool("ok", false)) passed++;
            }
            var json = new JsonObject();
            json["checks"] = checks;
            json["passed"] = passed;
            json["total"] = checks.Count;
            json["ok"] = passed == checks.Count;
            json["publicIp"] = publicIp;
            json["provider"] = provider;
            json["generatedAt"] = Util.Now();
            return json;
        }

        private static void Add(List<object> checks, string id, string label, bool ok, string detail, int ms)
        {
            var entry = new JsonObject();
            entry["id"] = id;
            entry["label"] = label;
            entry["ok"] = ok;
            entry["detail"] = detail ?? "";
            entry["ms"] = ms;
            checks.Add(entry);
        }
    }
}

