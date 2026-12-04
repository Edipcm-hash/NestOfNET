package com.nestofnet.mobile;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import com.nestofnet.mobile.data.DemoData;
import com.nestofnet.mobile.model.ScopeProfile;
import com.nestofnet.mobile.model.Snapshot;

import org.json.JSONObject;
import org.junit.Test;

public class SnapshotTest {

    @Test
    public void parsesDemoStatus() {
        Snapshot snap = Snapshot.from(new DemoData().status());
        assertTrue(snap.installed);
        assertTrue(snap.running);
        assertTrue(snap.healthy);
        assertEquals("connected", snap.effectiveState());
        assertEquals("warp", snap.mode);
        assertEquals("WARP", snap.modeLabel);
        assertEquals(84, snap.latencyMs);
        assertEquals("162.159.192.2", snap.endpointAddress);
        assertEquals(2408, snap.endpointPort);
        assertTrue(snap.tunPresent);
        assertEquals("104.28.249.207", snap.publicIp);
        assertEquals(3, snap.profiles.size());
        assertEquals("AS13335", snap.providerAsn);
        assertTrue(snap.hostRunning);
        assertTrue(snap.leakArmed);
        assertEquals(4, snap.leakRules);
        assertTrue(snap.autoConnect);
        assertEquals(2, snap.topApps.size());
    }

    @Test
    public void emptyJsonFallsBackToNotInstalled() {
        Snapshot snap = Snapshot.from(new JSONObject());
        assertFalse(snap.installed);
        assertEquals("not_installed", snap.effectiveState());
        assertEquals("auto", snap.mode);
        assertEquals(-1, snap.latencyMs);
        assertEquals(0, snap.profiles.size());
    }

    @Test
    public void nullJsonIsSafe() {
        Snapshot snap = Snapshot.from(null);
        assertFalse(snap.installed);
        assertEquals("not_installed", snap.effectiveState());
    }

    @Test
    public void runningButUnhealthyIsDegraded() throws Exception {
        JSONObject json = new JSONObject();
        json.put("installed", true);
        json.put("running", true);
        json.put("healthy", false);
        Snapshot snap = Snapshot.from(json);
        assertEquals("degraded", snap.effectiveState());
        assertFalse(snap.connected());
    }

    @Test
    public void connectingStateIsPreserved() throws Exception {
        JSONObject json = new JSONObject();
        json.put("installed", true);
        json.put("running", false);
        json.put("state", "connecting");
        assertEquals("connecting", Snapshot.from(json).effectiveState());
    }

    @Test
    public void findsProfileById() {
        Snapshot snap = Snapshot.from(new DemoData().status());
        ScopeProfile discord = snap.findProfile("discord");
        assertEquals("Discord", discord.name);
        assertTrue(discord.enabled);
    }

    @Test
    public void unknownFieldsAreIgnored() throws Exception {
        JSONObject json = new JSONObject();
        json.put("installed", true);
        json.put("unknownField", "x");
        assertEquals("disconnected", Snapshot.from(json).effectiveState());
    }
}

