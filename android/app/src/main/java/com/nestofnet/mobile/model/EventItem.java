package com.nestofnet.mobile.model;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

/** One entry of {@code GET /v1/events}. */
public final class EventItem {

    public int seq;
    public String time = "";
    public String kind = "";
    public String text = "";

    public static List<EventItem> list(JSONObject json) {
        List<EventItem> items = new ArrayList<EventItem>();
        if (json == null) return items;
        JSONArray array = json.optJSONArray("events");
        if (array == null) return items;
        for (int i = 0; i < array.length(); i++) {
            JSONObject row = array.optJSONObject(i);
            if (row == null) continue;
            EventItem item = new EventItem();
            item.seq = row.optInt("seq", 0);
            item.time = row.optString("time", "");
            item.kind = row.optString("kind", "");
            item.text = row.optString("text", "");
            items.add(item);
        }
        return items;
    }
}
