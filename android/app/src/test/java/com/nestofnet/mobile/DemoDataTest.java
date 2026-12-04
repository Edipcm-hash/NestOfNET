package com.nestofnet.mobile;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import com.nestofnet.mobile.data.DemoData;
import com.nestofnet.mobile.model.ProfilesInfo;
import com.nestofnet.mobile.model.Snapshot;

import org.json.JSONObject;
import org.junit.Test;

public class DemoDataTest {

    @Test
    public void disconnectAndReconnectChangeState() throws Exception {
        DemoData demo = new DemoData();
        assertTrue(Snapshot.from(demo.status()).connected());

        demo.command("disconnect", null);
        Snapshot offline = Snapshot.from(demo.status());
        assertFalse(offline.running);
        assertEquals("disconnected", offline.effectiveState());

        JSONObject extra = new JSONObject();
        extra.put("mode", "dpi");
        demo.command("connect", extra);
        Snapshot online = Snapshot.from(demo.status());
        assertTrue(online.connected());
        assertEquals("dpi", online.mode);
    }

    @Test
    public void setScopeTogglesProfile() throws Exception {
        DemoData demo = new DemoData();
        JSONObject scope = demo.scope();
        scope.put("allApps", true);
        JSONObject profiles = scope.getJSONArray("profiles").getJSONObject(0);
        profiles.put("enabled", false);
        JSONObject extra = new JSONObject();
        extra.put("scope", scope);
        demo.command("set-scope", extra);

        Snapshot snap = Snapshot.from(demo.status());
        assertTrue(snap.allApps);
        assertFalse(snap.findProfile("discord").enabled);
    }

    @Test
    public void profilesParse() {
        ProfilesInfo info = ProfilesInfo.from(new DemoData().profiles());
        assertEquals("default", info.active);
        assertEquals(3, info.profiles.size());
        assertTrue(info.profiles.get(0).active);
        assertEquals("NestHome", info.ssid);
    }

    @Test
    public void logsHaveLines() {
        assertEquals(6, new DemoData().logs("tunnel", 400).optJSONArray("lines").length());
        assertEquals(4, new DemoData().logs("guard", 400).optJSONArray("lines").length());
    }
}

