package com.nestofnet.mobile.model;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

/**
 * Wrapper around the scope JSON served by {@code GET /v1/scope}. The rule list itself
 * (process names, path regexes, domain suffixes) is preserved verbatim; the phone only
 * flips {@code enabled} / {@code allApps} / {@code mode} and posts the whole document back
 * with {@code set-scope}.
 */
public final class ScopeConfig {

    private final JSONObject raw;

    private ScopeConfig(JSONObject raw) {
        this.raw = raw;
    }

    public static ScopeConfig from(JSONObject raw) {
        return new ScopeConfig(raw == null ? new JSONObject() : raw);
    }

    public JSONObject raw() {
        return raw;
    }

    public boolean allApps() {
        return raw.optBoolean("allApps", false);
    }

    public void setAllApps(boolean value) {
        try {
            raw.put("allApps", value);
        } catch (JSONException ignored) {
        }
    }

    public String mode() {
        String mode = raw.optString("mode", "auto");
        return mode.length() == 0 ? "auto" : mode;
    }

    public void setMode(String mode) {
        try {
            raw.put("mode", mode);
        } catch (JSONException ignored) {
        }
    }

    public List<ScopeProfile> profiles() {
        List<ScopeProfile> list = new ArrayList<ScopeProfile>();
        JSONArray array = raw.optJSONArray("profiles");
        if (array == null) return list;
        for (int i = 0; i < array.length(); i++) {
            JSONObject item = array.optJSONObject(i);
            if (item == null) continue;
            ScopeProfile profile = new ScopeProfile();
            profile.id = item.optString("id", "");
            profile.kind = item.optString("kind", "custom");
            profile.name = item.optString("name", "Uygulama");
            profile.exe = item.optString("exe", "");
            profile.family = item.optString("family", "");
            profile.enabled = item.optBoolean("enabled", true);
            profile.processCount = item.optJSONArray("processNames") == null
                    ? 0 : item.optJSONArray("processNames").length();
            profile.domainCount = item.optJSONArray("domainSuffixes") == null
                    ? 0 : item.optJSONArray("domainSuffixes").length();
            profile.summary = profile.processCount + " süreç" +
                    (profile.domainCount > 0 ? " · " + profile.domainCount + " alan adı" : "");
            if (profile.id.length() == 0) continue;
            list.add(profile);
        }
        return list;
    }

    public ScopeProfile find(String id) {
        for (ScopeProfile profile : profiles()) {
            if (profile.id.equals(id)) return profile;
        }
        return null;
    }

    public void setEnabled(String id, boolean enabled) {
        JSONArray array = raw.optJSONArray("profiles");
        if (array == null) return;
        for (int i = 0; i < array.length(); i++) {
            JSONObject item = array.optJSONObject(i);
            if (item == null) continue;
            if (!id.equals(item.optString("id", ""))) continue;
            try {
                item.put("enabled", enabled);
            } catch (JSONException ignored) {
            }
        }
    }

    public String toJson() {
        return raw.toString();
    }

    public int enabledCustomCount() {
        int count = 0;
        for (ScopeProfile profile : profiles()) {
            if (profile.enabled && "custom".equals(profile.kind)) count++;
        }
        return count;
    }
}
