using System;
using System.Collections.Generic;
using System.IO;

namespace NestOfNET.Engine
{
    internal static class ConfigBuilder
    {
        public static JsonObject Tunnel(ScopeConfig scope, string mode, WarpAccount account, EndpointCandidate endpoint,
            int fragPort, int clashPort, string clashSecret, string logPath)
        {
            bool warpMode = string.Equals(mode, "warp", StringComparison.OrdinalIgnoreCase);
            var config = new JsonObject();
            config["log"] = LogSection(logPath, "info");
            config["experimental"] = ClashApi(clashPort, clashSecret);
            config["dns"] = DnsSection(warpMode ? null : "frag");
            config["inbounds"] = new object[] { TunInbound(scope) };
            config["outbounds"] = Outbounds(warpMode, fragPort);
            if (warpMode)
            {
                if (account == null || endpoint == null) throw new InvalidOperationException("WARP modu için hesap ve uç gerekli");
                config["endpoints"] = new object[] { WireGuardEndpoint(account, endpoint, scope.Keepalive) };
            }
            config["route"] = RouteSection(scope, warpMode);
            return config;
        }

        /// <summary>
        /// Adds a loopback mixed inbound used by the host for tunnel-side DNS/IP probes,
        /// routed to the same outbound as the scoped apps.
        /// </summary>
        public static void AddDiagnosticInbound(JsonObject config, int port, bool warpMode)
        {
            var diag = new JsonObject();
            diag["type"] = "mixed";
            diag["tag"] = "diag-in";
            diag["listen"] = "127.0.0.1";
            diag["listen_port"] = port;

            var inbounds = new List<object>();
            foreach (object item in config.GetArray("inbounds")) inbounds.Add(item);
            inbounds.Add(diag);
            config["inbounds"] = inbounds;

            JsonObject route = config.GetObject("route");
            if (route == null) return;
            string tunnel = warpMode ? "warp" : "frag";
            var rules = new List<object>();
            bool inserted = false;
            foreach (object item in route.GetArray("rules"))
            {
                rules.Add(item);
                if (!inserted)
                {
                    var rule = item as JsonObject;
                    if (rule != null && rule.GetString("action", "") == "hijack-dns")
                    {
                        var diagRule = new JsonObject();
                        diagRule["inbound"] = new object[] { "diag-in" };
                        diagRule["outbound"] = tunnel;
                        rules.Add(diagRule);
                        inserted = true;
                    }
                }
            }
            if (!inserted)
            {
                var diagRule = new JsonObject();
                diagRule["inbound"] = new object[] { "diag-in" };
                diagRule["outbound"] = tunnel;
                rules.Insert(0, diagRule);
            }
            route["rules"] = rules;
        }

        public static JsonObject Probe(WarpAccount account, EndpointCandidate endpoint, int listenPort, string logPath)
        {
            var config = new JsonObject();
            config["log"] = LogSection(logPath, "warn");
            config["dns"] = DnsSection(null);
            config["inbounds"] = new object[]
            {
                new JsonObject()
                    .Add("type", "mixed")
                    .Add("tag", "probe-in")
                    .Add("listen", "127.0.0.1")
                    .Add("listen_port", listenPort)
            };
            config["outbounds"] = new object[] { new JsonObject().Add("type", "direct").Add("tag", "direct") };
            config["endpoints"] = new object[] { WireGuardEndpoint(account, endpoint, 25) };
            var rules = new List<object>();
            rules.Add(new JsonObject().Add("action", "sniff"));
            rules.Add(new JsonObject().Add("protocol", "dns").Add("action", "hijack-dns"));
            rules.Add(new JsonObject().Add("domain_suffix", Domains()).Add("outbound", "warp"));
            var route = new JsonObject();
            route["default_domain_resolver"] = "doh";
            route["auto_detect_interface"] = true;
            route["rules"] = rules;
            route["final"] = "direct";
            config["route"] = route;
            return config;
        }

        private static JsonObject LogSection(string path, string level)
        {
            var log = new JsonObject();
            log["level"] = level;
            log["timestamp"] = true;
            if (!string.IsNullOrEmpty(path)) log["output"] = path;
            return log;
        }

        private static JsonObject ClashApi(int port, string secret)
        {
            var api = new JsonObject();
            api["external_controller"] = "127.0.0.1:" + port.ToString();
            if (!string.IsNullOrEmpty(secret)) api["secret"] = secret;
            api["default_mode"] = "rule";
            var experimental = new JsonObject();
            experimental["clash_api"] = api;
            return experimental;
        }

        private static JsonObject DnsSection(string detour)
        {
            var doh = new JsonObject();
            doh["type"] = "https";
            doh["tag"] = "doh";
            doh["server"] = "1.1.1.1";
            doh["path"] = "/dns-query";
            if (!string.IsNullOrEmpty(detour)) doh["detour"] = detour;

            var fallback = new JsonObject();
            fallback["type"] = "https";
            fallback["tag"] = "doh-google";
            fallback["server"] = "8.8.8.8";
            fallback["path"] = "/dns-query";
            if (!string.IsNullOrEmpty(detour)) fallback["detour"] = detour;

            var dns = new JsonObject();
            dns["servers"] = new object[] { doh, fallback };
            dns["final"] = "doh";
            dns["strategy"] = "prefer_ipv4";
            return dns;
        }

        private static JsonObject TunInbound(ScopeConfig scope)
        {
            var inbound = new JsonObject();
            inbound["type"] = "tun";
            inbound["tag"] = "tun-in";
            inbound["interface_name"] = AppInfo.TunName;
            inbound["address"] = new object[] { scope.TunAddress };
            inbound["mtu"] = scope.Mtu;
            inbound["auto_route"] = true;
            inbound["strict_route"] = false;
            inbound["stack"] = "mixed";
            return inbound;
        }

        private static object[] Outbounds(bool warpMode, int fragPort)
        {
            var direct = new JsonObject().Add("type", "direct").Add("tag", "direct");
            if (warpMode) return new object[] { direct };
            var frag = new JsonObject()
                .Add("type", "http")
                .Add("tag", "frag")
                .Add("server", "127.0.0.1")
                .Add("server_port", fragPort);
            return new object[] { direct, frag };
        }

        private static JsonObject RouteSection(ScopeConfig scope, bool warpMode)
        {
            var rules = new List<object>();
            rules.Add(new JsonObject().Add("action", "sniff"));
            rules.Add(new JsonObject().Add("protocol", "dns").Add("action", "hijack-dns"));

            string tunnel = warpMode ? "warp" : "frag";
            if (scope.AllApps)
            {
                var privateRule = new JsonObject();
                privateRule["ip_is_private"] = true;
                privateRule["outbound"] = "direct";
                rules.Add(privateRule);
            }

            List<string> domains = scope.EnabledDomains();
            if (domains.Count > 0)
            {
                var domainRule = new JsonObject();
                if (!warpMode) domainRule["network"] = "tcp";
                domainRule["domain_suffix"] = Util.ToObjectArray(domains);
                domainRule["outbound"] = tunnel;
                rules.Add(domainRule);
            }

            List<string> processes = scope.EnabledProcessNames(warpMode);
            if (processes.Count > 0)
            {
                var processRule = new JsonObject();
                if (!warpMode) processRule["network"] = "tcp";
                processRule["process_name"] = Util.ToObjectArray(processes);
                processRule["outbound"] = tunnel;
                rules.Add(processRule);
            }

            List<string> regexes = scope.EnabledPathRegexes();
            if (regexes.Count > 0)
            {
                var pathRule = new JsonObject();
                if (!warpMode) pathRule["network"] = "tcp";
                pathRule["process_path_regex"] = Util.ToObjectArray(regexes);
                pathRule["outbound"] = tunnel;
                rules.Add(pathRule);
            }

            var route = new JsonObject();
            route["default_domain_resolver"] = "doh";
            route["auto_detect_interface"] = true;
            route["rules"] = rules;
            route["final"] = scope.AllApps ? tunnel : "direct";
            return route;
        }

        public static JsonObject WireGuardEndpoint(WarpAccount account, EndpointCandidate endpoint, int keepalive)
        {
            bool hasV6 = Network.HasIpv6();
            var addresses = new List<object>();
            if (!string.IsNullOrEmpty(account.AddressV4)) addresses.Add(account.AddressV4 + "/32");
            var allowed = new List<object>();
            allowed.Add("0.0.0.0/0");
            if (hasV6)
            {
                if (!string.IsNullOrEmpty(account.AddressV6)) addresses.Add(account.AddressV6 + "/128");
                allowed.Add("::/0");
            }

            var peer = new JsonObject();
            peer["address"] = endpoint.Address;
            peer["port"] = endpoint.Port;
            peer["public_key"] = account.PeerPublicKey;
            var reserved = new List<object>();
            foreach (int value in account.Reserved) reserved.Add(value);
            peer["reserved"] = reserved;
            peer["allowed_ips"] = allowed;
            peer["persistent_keepalive_interval"] = keepalive;

            var wireguard = new JsonObject();
            wireguard["type"] = "wireguard";
            wireguard["tag"] = "warp";
            wireguard["address"] = addresses;
            wireguard["private_key"] = account.PrivateKey;
            wireguard["mtu"] = 1280;
            wireguard["peers"] = new object[] { peer };
            return wireguard;
        }

        private static List<string> Domains()
        {
            return new List<string>(new string[]
            {
                "discord.com", "discord.gg", "discordapp.com", "discordapp.net", "discord.media",
                "discordstatus.com", "discord.co", "discordapp.io", "discordsays.com", "discordmerch.com"
            });
        }

        public static bool Write(string path, JsonObject config)
        {
            try
            {
                Json.WriteFile(path, config);
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Config yazılamadı: " + ex.Message);
                return false;
            }
        }

        public static bool Check(string singBoxPath, string configPath, out string output)
        {
            output = "";
            if (!File.Exists(singBoxPath))
            {
                output = "sing-box bulunamadı";
                return false;
            }
            ProcessResult result = Shell.Run(singBoxPath, "check -c " + Shell.Quote(configPath), 25000);
            output = result.Output;
            return result.ExitCode == 0;
        }
    }
}
