package com.nestofnet.mobile.model;

import org.json.JSONArray;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

/** One point of {@code GET /v1/traffic}. */
public final class TrafficSample {

    public long time;
    public long down;
    public long up;

    public static List<TrafficSample> list(JSONObject json) {
        List<TrafficSample> samples = new ArrayList<TrafficSample>();
        if (json == null) return samples;
        JSONArray array = json.optJSONArray("samples");
        if (array == null) return samples;
        for (int i = 0; i < array.length(); i++) {
            JSONObject row = array.optJSONObject(i);
            if (row == null) continue;
            TrafficSample sample = new TrafficSample();
            sample.time = row.optLong("t", 0);
            sample.down = Math.max(0, row.optLong("down", 0));
            sample.up = Math.max(0, row.optLong("up", 0));
            samples.add(sample);
        }
        return samples;
    }
}
