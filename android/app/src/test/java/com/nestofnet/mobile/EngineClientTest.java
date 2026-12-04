package com.nestofnet.mobile;

import static org.junit.Assert.assertEquals;

import com.nestofnet.mobile.net.EngineClient;

import org.junit.Test;

public class EngineClientTest {

    @Test
    public void hostNormalization() {
        assertEquals("192.168.1.10", EngineClient.normalizeHost("192.168.1.10"));
        assertEquals("192.168.1.10", EngineClient.normalizeHost(" http://192.168.1.10/ "));
        assertEquals("192.168.1.10", EngineClient.normalizeHost("https://192.168.1.10:9098/x"));
        assertEquals("10.0.2.2", EngineClient.normalizeHost("10.0.2.2:9098"));
        assertEquals("", EngineClient.normalizeHost(null));
    }

    @Test
    public void urlUsesDefaultPortWhenInvalid() {
        assertEquals("http://127.0.0.1:9098/v1/status", EngineClient.buildUrl("127.0.0.1", 0, "/v1/status"));
        assertEquals("http://127.0.0.1:9098/v1/status", EngineClient.buildUrl("127.0.0.1", 99999, "/v1/status"));
    }

    @Test
    public void urlKeepsCustomPort() {
        assertEquals("http://10.0.2.2:19098/v1/status", EngineClient.buildUrl("10.0.2.2", 19098, "/v1/status"));
    }
}
