package com.nestofnet.mobile;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertTrue;

import com.nestofnet.mobile.data.DemoData;
import com.nestofnet.mobile.model.ScopeConfig;
import com.nestofnet.mobile.model.ScopeProfile;

import org.json.JSONObject;
import org.junit.Test;

public class ScopeConfigTest {

    @Test
    public void parsesProfiles() {
        ScopeConfig scope = ScopeConfig.from(new DemoData().scope());
        assertEquals(3, scope.profiles().size());
        assertEquals("auto", scope.mode());
        assertFalse(scope.allApps());
        ScopeProfile discord = scope.find("discord");
        assertEquals(3, discord.processCount);
        assertEquals(4, discord.domainCount);
        assertTrue(discord.enabled);
    }

    @Test
    public void togglingKeepsOtherRuleFields() throws Exception {
        ScopeConfig scope = ScopeConfig.from(new DemoData().scope());
        scope.setEnabled("discord", false);
        JSONObject raw = new JSONObject(scope.toJson());
        JSONObject discord = null;
        for (int i = 0; i < raw.getJSONArray("profiles").length(); i++) {
            JSONObject row = raw.getJSONArray("profiles").getJSONObject(i);
            if ("discord".equals(row.optString("id"))) discord = row;
        }
        assertFalse(discord.getBoolean("enabled"));
        assertEquals(3, discord.getJSONArray("processNames").length());
        assertEquals(4, discord.getJSONArray("domainSuffixes").length());
        assertEquals("Discord", discord.optString("name"));
    }

    @Test
    public void allAppsAndModeAreMutable() throws Exception {
        ScopeConfig scope = ScopeConfig.from(new DemoData().scope());
        scope.setAllApps(true);
        scope.setMode("dpi");
        ScopeConfig round = ScopeConfig.from(new JSONObject(scope.toJson()));
        assertTrue(round.allApps());
        assertEquals("dpi", round.mode());
    }

    @Test
    public void missingFieldsAreSafe() throws Exception {
        ScopeConfig scope = ScopeConfig.from(new JSONObject());
        assertFalse(scope.allApps());
        assertEquals("auto", scope.mode());
        assertEquals(0, scope.profiles().size());
        scope.setEnabled("yok", true);
        scope.setAllApps(true);
        scope.setMode("warp");
        assertEquals("warp", ScopeConfig.from(new JSONObject(scope.toJson())).mode());
    }

    @Test
    public void enabledCustomCountOnlyCountsCustomProfiles() {
        ScopeConfig scope = ScopeConfig.from(new DemoData().scope());
        assertEquals(0, scope.enabledCustomCount());
        scope.setEnabled("app-curl", true);
        assertEquals(1, scope.enabledCustomCount());
    }
}

