package com.nestofnet.mobile.model;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

/** Parsed {@code GET /v1/status}. Unknown or missing fields fall back to safe defaults. */
public final class Snapshot {

    public boolean installed;
    public boolean running;
    public boolean healthy;
    public String state = "not_installed";
    public String mode = "auto";
    public String modeLabel = "Otomatik";
    public boolean autoMode = true;

    public boolean autoConnect = true;
    public boolean autoFallback = true;
    public boolean killSwitch = true;
    public boolean leakArmed;
    public int leakRules;

    public boolean serviceInstalled;
    public boolean serviceRunning;

    public String endpointAddress = "";
    public int endpointPort;
    public int endpointMs = -1;

    public boolean tunPresent;
    public String tunStatus = "Down";

    public boolean dnsOk;
    public int dnsMs = -1;

    public boolean latencyOk;
    public int latencyMs = -1;
    public final List<Integer> latencySamples = new ArrayList<Integer>();

    public String publicIp = "";
    public String providerName = "";
    public String providerAsn = "";
    public String providerOrg = "";
    public String providerCountry = "";

    public long rx;
    public long tx;
    public long rxBps;
    public long txBps;
    public long todayRx;
    public long todayTx;

    public boolean allApps;
    public final List<ScopeProfile> profiles = new ArrayList<ScopeProfile>();
    public boolean browserOk;
    public String browserName = "";
    public String browserFamily = "";
    public String browserExe = "";

    public boolean hostRunning;
    public long uptime;
    public int controlPort;

    public int repairs;
    public String healStatus = "";
    public String lastError = "";
    public String updatedAt = "";
    public String appVersion = "";
    public String engineVersion = "";
    public final List<TopApp> topApps = new ArrayList<TopApp>();

    public static Snapshot from(JSONObject json) {
        Snapshot snapshot = new Snapshot();
        if (json == null) return snapshot;

        snapshot.installed = json.optBoolean("installed", false);
        snapshot.running = json.optBoolean("running", false);
        snapshot.healthy = json.optBoolean("healthy", false);
        snapshot.state = json.optString("state", snapshot.installed ? "disconnected" : "not_installed");
        snapshot.mode = json.optString("mode", "auto");
        snapshot.modeLabel = json.optString("modeLabel", "Otomatik");
        snapshot.autoMode = json.optBoolean("autoMode", true);
        snapshot.publicIp = json.optString("publicIp", "");
        snapshot.lastError = json.optString("lastError", "");
        snapshot.updatedAt = json.optString("updatedAt", "");
        snapshot.appVersion = json.optString("version", "");
        snapshot.engineVersion = json.optString("engineVersion", "");

        JSONObject endpoint = json.optJSONObject("endpoint");
        if (endpoint != null) {
            snapshot.endpointAddress = endpoint.optString("address", "");
            snapshot.endpointPort = endpoint.optInt("port", 0);
            snapshot.endpointMs = endpoint.optInt("ms", -1);
        }

        JSONObject tun = json.optJSONObject("tun");
        if (tun != null) {
            snapshot.tunPresent = tun.optBoolean("present", false);
            snapshot.tunStatus = tun.optString("status", "Down");
        }

        JSONObject dns = json.optJSONObject("dns");
        if (dns != null) {
            snapshot.dnsOk = dns.optBoolean("ok", false);
            snapshot.dnsMs = dns.optInt("ms", -1);
        }

        JSONObject latency = json.optJSONObject("latency");
        if (latency != null) {
            snapshot.latencyOk = latency.optBoolean("ok", false);
            snapshot.latencyMs = latency.optInt("ms", -1);
            JSONArray samples = latency.optJSONArray("samples");
            if (samples != null) {
                for (int i = 0; i < samples.length(); i++) snapshot.latencySamples.add(samples.optInt(i, -1));
            }
        }

        JSONObject provider = json.optJSONObject("provider");
        if (provider != null) {
            snapshot.providerName = provider.optString("name", "");
            snapshot.providerAsn = provider.optString("asn", "");
            snapshot.providerOrg = provider.optString("org", "");
            snapshot.providerCountry = provider.optString("country", "");
        }

        JSONObject traffic = json.optJSONObject("traffic");
        if (traffic != null) {
            snapshot.rx = traffic.optLong("rx", 0);
            snapshot.tx = traffic.optLong("tx", 0);
            snapshot.rxBps = traffic.optLong("rxBps", 0);
            snapshot.txBps = traffic.optLong("txBps", 0);
            snapshot.todayRx = traffic.optLong("todayRx", 0);
            snapshot.todayTx = traffic.optLong("todayTx", 0);
        }

        JSONObject scope = json.optJSONObject("scope");
        if (scope != null) {
            snapshot.allApps = scope.optBoolean("allApps", false);
            ScopeConfig config = ScopeConfig.from(scope);
            snapshot.profiles.addAll(config.profiles());
            JSONObject browser = scope.optJSONObject("browser");
            if (browser != null) {
                snapshot.browserOk = browser.optBoolean("ok", false);
                snapshot.browserName = browser.optString("name", "");
                snapshot.browserFamily = browser.optString("family", "");
                snapshot.browserExe = browser.optString("exe", "");
            }
        }

        JSONObject host = json.optJSONObject("host");
        if (host != null) {
            snapshot.hostRunning = host.optBoolean("running", false);
            snapshot.uptime = host.optLong("uptimeSec", 0);
            snapshot.controlPort = host.optInt("controlPort", 0);
        }

        JSONObject heal = json.optJSONObject("heal");
        if (heal != null) {
            snapshot.repairs = heal.optInt("repairs", 0);
            snapshot.healStatus = heal.optString("status", "");
        }

        JSONObject engine = json.optJSONObject("engine");
        if (engine != null) {
            snapshot.autoConnect = engine.optBoolean("autoConnect", true);
            snapshot.autoFallback = engine.optBoolean("autoFallback", true);
            snapshot.killSwitch = engine.optBoolean("killSwitch", true);
        }

        JSONObject leak = json.optJSONObject("leakGuard");
        if (leak != null) {
            snapshot.leakArmed = leak.optBoolean("armed", false);
            snapshot.leakRules = leak.optInt("rules", 0);
        }

        JSONObject service = json.optJSONObject("service");
        if (service != null) {
            snapshot.serviceInstalled = service.optBoolean("installed", false);
            snapshot.serviceRunning = service.optBoolean("running", false);
        }

        JSONArray apps = json.optJSONArray("topApps");
        if (apps != null) {
            for (int i = 0; i < apps.length(); i++) {
                JSONObject app = apps.optJSONObject(i);
                if (app == null) continue;
                TopApp item = new TopApp();
                item.name = app.optString("name", "");
                item.rx = app.optLong("rx", 0);
                item.tx = app.optLong("tx", 0);
                snapshot.topApps.add(item);
            }
        }
        return snapshot;
    }

    /**
     * Same normalisation the Windows UI uses: a running but unhealthy tunnel is
     * "degraded", a desired-but-not-running tunnel is "connecting".
     */
    public String effectiveState() {
        if (!installed) return "not_installed";
        if (running && healthy) return "connected";
        if (running) return "degraded";
        if ("connecting".equals(state)) return "connecting";
        return "disconnected";
    }

    public boolean connected() {
        return "connected".equals(effectiveState());
    }

    public ScopeProfile findProfile(String id) {
        for (ScopeProfile profile : profiles) {
            if (profile.id.equals(id)) return profile;
        }
        return null;
    }
}
