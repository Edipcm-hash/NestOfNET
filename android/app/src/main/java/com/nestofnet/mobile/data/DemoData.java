package com.nestofnet.mobile.data;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Date;
import java.util.List;
import java.util.Locale;

/**
 * Self-contained fake engine used by the demo mode, screenshots and UI tests. It answers
 * with the same JSON shapes as the Windows service so the whole UI can be exercised
 * without a PC.
 */
public final class DemoData {

    private boolean installed = true;
    private boolean running = true;
    private boolean healthy = true;
    private String mode = "warp";
    private boolean allApps;
    private int events = 4;
    private final JSONObject scope;
    private final List<long[]> samples = new ArrayList<long[]>();
    private final long startedAt = System.currentTimeMillis() / 1000L - 512;
    private long rx = 36L * 1024 * 1024 + 512 * 1024;
    private long tx = 9L * 1024 * 1024 + 256 * 1024;

    public DemoData() {
        scope = defaultScope();
        long now = System.currentTimeMillis() / 1000L;
        for (int i = 0; i < 60; i++) {
            double wave = 0.5 + 0.5 * Math.sin(i / 6.0);
            long down = (long) ((260 * 1024) + wave * 1.4 * 1024 * 1024);
            long up = (long) ((40 * 1024) + (0.5 + 0.5 * Math.sin(i / 4.0)) * 240 * 1024);
            samples.add(new long[] { now - (59 - i) * 2L, down, up });
        }
    }

    public JSONObject status() {
        JSONObject json = new JSONObject();
        try {
            json.put("app", "NestOfNET");
            json.put("version", "2.0.0");
            json.put("engineVersion", "2.0.0");
            json.put("installed", installed);
            json.put("running", running);
            json.put("healthy", healthy && running);
            json.put("state", !installed ? "not_installed" : (running ? (healthy ? "connected" : "degraded") : "disconnected"));
            json.put("mode", mode);
            json.put("modeLabel", "warp".equals(mode) ? "WARP" : ("dpi".equals(mode) ? "DPI" : "Otomatik"));
            json.put("autoMode", "auto".equals(mode));

            if (running) {
                JSONObject endpoint = new JSONObject();
                endpoint.put("address", "162.159.192.2");
                endpoint.put("port", 2408);
                endpoint.put("ms", 84);
                json.put("endpoint", endpoint);
            } else {
                json.put("endpoint", JSONObject.NULL);
            }

            JSONObject tun = new JSONObject();
            tun.put("name", "NestOfNET");
            tun.put("present", running);
            tun.put("status", running ? "Up" : "Down");
            tun.put("rxBytes", rx);
            tun.put("txBytes", tx);
            json.put("tun", tun);

            JSONObject dns = new JSONObject();
            dns.put("ok", running);
            dns.put("ms", running ? 38 : -1);
            dns.put("detail", "1.1.1.1 · DoH");
            json.put("dns", dns);

            JSONObject latency = new JSONObject();
            latency.put("ok", running);
            latency.put("ms", running ? 84 : -1);
            JSONArray latencySamples = new JSONArray();
            for (int i = 0; i < 12; i++) latencySamples.put(78 + (i * 7) % 22);
            latency.put("samples", latencySamples);
            json.put("latency", latency);

            json.put("publicIp", running ? "104.28.249.207" : "");
            JSONObject provider = new JSONObject();
            provider.put("ip", "104.28.249.207");
            provider.put("asn", "AS13335");
            provider.put("name", "Cloudflare, Inc.");
            provider.put("org", "Cloudflare, Inc.");
            provider.put("country", "US");
            json.put("provider", provider);

            JSONObject traffic = new JSONObject();
            traffic.put("rx", rx);
            traffic.put("tx", tx);
            traffic.put("rxBps", running ? 1_760_000 : 0);
            traffic.put("txBps", running ? 280_000 : 0);
            traffic.put("todayRx", 122L * 1024 * 1024);
            traffic.put("todayTx", 36L * 1024 * 1024);
            json.put("traffic", traffic);

            JSONObject scopeJson = new JSONObject(scope.toString());
            scopeJson.put("allApps", allApps);
            JSONObject browser = new JSONObject();
            browser.put("ok", true);
            browser.put("name", "Brave");
            browser.put("family", "brave");
            browser.put("exe", "C:\\Program Files\\BraveSoftware\\brave.exe");
            scopeJson.put("browser", browser);
            json.put("scope", scopeJson);

            JSONObject host = new JSONObject();
            host.put("running", true);
            host.put("pid", 13016);
            host.put("uptimeSec", Math.max(60, System.currentTimeMillis() / 1000L - startedAt));
            host.put("controlPort", 9098);
            json.put("host", host);

            JSONObject service = new JSONObject();
            service.put("name", "NestOfNET");
            service.put("installed", true);
            service.put("running", true);
            json.put("service", service);

            JSONObject heal = new JSONObject();
            heal.put("repairs", 2);
            heal.put("status", "ok");
            json.put("heal", heal);

            JSONObject engine = new JSONObject();
            engine.put("autoConnect", true);
            engine.put("autoFallback", true);
            engine.put("killSwitch", true);
            json.put("engine", engine);

            JSONObject leak = new JSONObject();
            leak.put("armed", running);
            leak.put("rules", running ? 4 : 0);
            json.put("leakGuard", leak);

            JSONArray topApps = new JSONArray();
            topApps.put(top("Discord.exe", 18L * 1024 * 1024, 4L * 1024 * 1024));
            topApps.put(top("brave.exe", 12L * 1024 * 1024, 3L * 1024 * 1024));
            json.put("topApps", topApps);
            json.put("lastError", healthy ? "" : "Tünel trafik taşımıyor");
            json.put("updatedAt", new SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US).format(new Date()));
        } catch (JSONException ignored) {
        }
        return json;
    }

    public JSONObject traffic() {
        JSONObject json = new JSONObject();
        try {
            JSONArray array = new JSONArray();
            for (long[] sample : samples) {
                JSONObject row = new JSONObject();
                row.put("t", sample[0]);
                row.put("down", running ? sample[1] : 0);
                row.put("up", running ? sample[2] : 0);
                array.put(row);
            }
            json.put("samples", array);
            json.put("todayRx", 122L * 1024 * 1024);
            json.put("todayTx", 36L * 1024 * 1024);
            json.put("sessionRx", rx);
            json.put("sessionTx", tx);
            json.put("rxBps", running ? 1_760_000 : 0);
            json.put("txBps", running ? 280_000 : 0);
        } catch (JSONException ignored) {
        }
        return json;
    }

    public JSONObject scope() {
        try {
            JSONObject json = new JSONObject(scope.toString());
            json.put("allApps", allApps);
            return json;
        } catch (JSONException ex) {
            return new JSONObject();
        }
    }

    public JSONObject profiles() {
        JSONObject json = new JSONObject();
        try {
            JSONArray array = new JSONArray();
            array.put(profile("default", "Varsayılan", "3 profil · seçili uygulamalar", true));
            array.put(profile("ev", "Ev", "3 profil · seçili uygulamalar", false));
            array.put(profile("ofis", "Ofis", "2 profil · seçili uygulamalar", false));
            json.put("active", "default");
            json.put("profiles", array);
            json.put("ssid", "NestHome");
        } catch (JSONException ignored) {
        }
        return json;
    }

    public JSONObject events(int after) {
        JSONObject json = new JSONObject();
        try {
            JSONArray array = new JSONArray();
            addEvent(array, 1, "connect", "Bağlandı · WARP · 84 ms");
            addEvent(array, 2, "mode", "WARP sağlıksız: DPI motoruna geçildi");
            addEvent(array, 3, "heal", "Tünel süreçleri düştü, yeniden başlatıldı");
            addEvent(array, 4, "profile", "Profil: Varsayılan");
            json.put("events", array);
        } catch (JSONException ignored) {
        }
        return json;
    }

    public JSONObject logs(String name, int tail) {
        JSONObject json = new JSONObject();
        try {
            JSONArray array = new JSONArray();
            String[] lines;
            if ("tunnel".equals(name)) {
                lines = new String[] {
                        "====> Cable Engine · WARP · 162.159.192.2:2408",
                        "[ OK ] el sıkışma tamam · 71 ms",
                        "[ OK ] TUN NestOfNET · 172.19.0.1/30 · MTU 1400",
                        "[WARN] kapsam dışı akış doğrudan hatta bırakıldı",
                        "[ OK ] Discord API 200 · 84 ms",
                        "[ OK ] tünel sağlıklı · rx 36.5 MB · tx 9.2 MB"
                };
            } else if ("frag".equals(name)) {
                lines = new String[] {
                        "parçalayıcı · mod tlsrec · gecikme 3 ms",
                        "split 458B at 1641 (sni@discord.com)",
                        "split 512B at 1650 (sni@gateway.discord.gg)",
                        "[ OK ] iki TLS kaydı gönderildi"
                };
            } else if ("guard".equals(name)) {
                lines = new String[] {
                        "koruyucu · 4 kural · armed",
                        "kapsam: Discord.exe, brave.exe",
                        "[ OK ] tünel sağlıklı, kurallar kaldırıldı",
                        "koruyucu · yeniden kuruldu · 4 kural"
                };
            } else {
                lines = new String[] {
                        "==== NestOfNET host " + new SimpleDateFormat("yyyy-MM-dd HH:mm:ss", Locale.US).format(new Date()) + " ====",
                        "[ OK ] Motor hazır · Cable Engine gömülü",
                        "[ OK ] Tek uygulama: NestOfNET",
                        "[ OK ] Uç: 162.159.192.2:2408 · 84 ms",
                        "[ OK ] Tünel hazır · WARP · 84 ms",
                        "[WARN] bant genişliği ölçümü: 1.8 MB/s",
                        "[ OK ] Kapsam: Discord + Brave + 0 özel uygulama",
                        "[ OK ] Motor sağlıklı · kontrol 127.0.0.1:9098"
                };
            }
            for (String line : lines) array.put(line);
            json.put("name", name);
            json.put("lines", array);
        } catch (JSONException ignored) {
        }
        return json;
    }

    public JSONObject command(String action, JSONObject extra) {
        JSONObject json = new JSONObject();
        try {
            json.put("ok", true);
            if ("connect".equals(action)) {
                if (extra != null && extra.has("mode")) mode = extra.optString("mode", mode);
                if ("auto".equals(mode)) mode = "warp";
                installed = true;
                running = true;
                healthy = true;
                json.put("message", "Bağlandı");
            } else if ("disconnect".equals(action)) {
                running = false;
                healthy = false;
                json.put("message", "Bağlantı kesildi");
            } else if ("repair".equals(action) || "reconnect".equals(action)) {
                running = true;
                healthy = true;
                json.put("message", "Onarıldı");
            } else if ("set-mode".equals(action)) {
                mode = extra == null ? mode : extra.optString("mode", mode);
                json.put("message", "Mod değişti");
            } else if ("set-scope".equals(action)) {
                JSONObject incoming = extra == null ? null : extra.optJSONObject("scope");
                if (incoming != null) {
                    allApps = incoming.optBoolean("allApps", allApps);
                    JSONArray profiles = incoming.optJSONArray("profiles");
                    if (profiles != null) {
                        for (int i = 0; i < profiles.length(); i++) {
                            JSONObject row = profiles.optJSONObject(i);
                            if (row == null) continue;
                            String id = row.optString("id", "");
                            JSONArray target = scope.optJSONArray("profiles");
                            if (target == null) continue;
                            for (int t = 0; t < target.length(); t++) {
                                JSONObject existing = target.optJSONObject(t);
                                if (existing != null && id.equals(existing.optString("id", ""))) {
                                    existing.put("enabled", row.optBoolean("enabled", true));
                                }
                            }
                        }
                    }
                }
                json.put("message", "Kapsam güncellendi");
            } else if ("set-profile".equals(action)) {
                json.put("message", "Profil değişti");
            } else if ("save-profile".equals(action)) {
                json.put("id", "profil" + (++events));
                json.put("message", "Profil kaydedildi");
            } else if ("delete-profile".equals(action)) {
                json.put("message", "Profil silindi");
            } else if ("set-settings".equals(action)) {
                json.put("message", "Ayarlar kaydedildi");
            }
        } catch (JSONException ignored) {
        }
        return json;
    }

    private static JSONObject top(String name, long down, long up) {
        JSONObject json = new JSONObject();
        try {
            json.put("name", name);
            json.put("rx", down);
            json.put("tx", up);
        } catch (JSONException ignored) {
        }
        return json;
    }

    private static JSONObject profile(String id, String name, String summary, boolean active) {
        JSONObject json = new JSONObject();
        try {
            json.put("id", id);
            json.put("name", name);
            json.put("summary", summary);
            json.put("ssids", new JSONArray());
            json.put("start", "");
            json.put("end", "");
            json.put("active", active);
        } catch (JSONException ignored) {
        }
        return json;
    }

    private static void addEvent(JSONArray array, int seq, String kind, String text) {
        JSONObject json = new JSONObject();
        try {
            json.put("seq", seq);
            json.put("time", "0" + (5 + seq) + ":" + (10 + seq) + ":00");
            json.put("kind", kind);
            json.put("text", text);
            array.put(json);
        } catch (JSONException ignored) {
        }
    }

    private static JSONObject defaultScope() {
        JSONObject scope = new JSONObject();
        try {
            scope.put("version", 1);
            scope.put("mode", "auto");
            scope.put("allApps", false);
            JSONArray profiles = new JSONArray();
            profiles.put(scopeProfile("discord", "builtin", "Discord", true,
                    new String[] { "Discord.exe", "DiscordPTB.exe", "Update.exe" },
                    new String[] { "(?i).*[\\\\/]Discord[\\\\/].*" },
                    new String[] { "discord.com", "discord.gg", "discordapp.com", "discordapp.net" }));
            profiles.put(scopeProfile("browser", "browser", "Brave", true,
                    new String[] { "brave.exe" },
                    new String[] { "(?i)^C:\\\\Program Files\\\\BraveSoftware\\\\.*$" },
                    new String[0]));
            profiles.put(scopeProfile("app-curl", "custom", "curl.exe", false,
                    new String[] { "curl.exe" },
                    new String[] { "(?i)^C:\\\\Windows\\\\System32\\\\curl.exe$" },
                    new String[0]));
            scope.put("profiles", profiles);
        } catch (JSONException ignored) {
        }
        return scope;
    }

    private static JSONObject scopeProfile(String id, String kind, String name, boolean enabled,
                                           String[] processes, String[] paths, String[] domains) {
        JSONObject json = new JSONObject();
        try {
            json.put("id", id);
            json.put("kind", kind);
            json.put("name", name);
            json.put("enabled", enabled);
            json.put("processNames", new JSONArray(processes));
            json.put("pathRegexes", new JSONArray(paths));
            json.put("domainSuffixes", new JSONArray(domains));
        } catch (JSONException ignored) {
        }
        return json;
    }
}
