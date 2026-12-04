package com.nestofnet.mobile.model;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

/** Parsed {@code GET /v1/profiles}. */
public final class ProfilesInfo {

    public String active = "";
    public String ssid = "";
    public final List<ProfileInfo> profiles = new ArrayList<ProfileInfo>();

    public static ProfilesInfo from(JSONObject json) {
        ProfilesInfo info = new ProfilesInfo();
        if (json == null) return info;
        info.active = json.optString("active", "");
        info.ssid = json.optString("ssid", "");
        JSONArray array = json.optJSONArray("profiles");
        if (array == null) return info;
        for (int i = 0; i < array.length(); i++) {
            JSONObject row = array.optJSONObject(i);
            if (row == null) continue;
            ProfileInfo profile = new ProfileInfo();
            profile.id = row.optString("id", "");
            profile.name = row.optString("name", "");
            profile.summary = row.optString("summary", "");
            profile.start = row.optString("start", "");
            profile.end = row.optString("end", "");
            JSONArray ssids = row.optJSONArray("ssids");
            StringBuilder builder = new StringBuilder();
            if (ssids != null) {
                for (int s = 0; s < ssids.length(); s++) {
                    if (builder.length() > 0) builder.append(", ");
                    builder.append(ssids.optString(s, ""));
                }
            }
            profile.ssids = builder.toString();
            profile.active = profile.id.equals(info.active);
            if (profile.id.length() == 0) continue;
            info.profiles.add(profile);
        }
        return info;
    }

    public ProfileInfo find(String id) {
        for (ProfileInfo profile : profiles) {
            if (profile.id.equals(id)) return profile;
        }
        return null;
    }
}
