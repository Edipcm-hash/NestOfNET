package com.nestofnet.mobile;

import static org.junit.Assert.assertEquals;

import com.nestofnet.mobile.util.Fmt;

import org.junit.Test;

public class FmtTest {

    @Test
    public void bytesUsesBinaryUnits() {
        assertEquals("0 B", Fmt.bytes(0));
        assertEquals("512 B", Fmt.bytes(512));
        assertEquals("1.00 KB", Fmt.bytes(1024));
        assertEquals("1.50 MB", Fmt.bytes(1024L * 1024L + 512 * 1024));
        assertEquals("2.00 GB", Fmt.bytes(2L * 1024 * 1024 * 1024));
    }

    @Test
    public void bytesClampsNegativeValues() {
        assertEquals("—", Fmt.bytes(-1));
    }

    @Test
    public void rateAppendsPerSecond() {
        assertEquals("1.00 KB/s", Fmt.rate(1024));
    }

    @Test
    public void durationIsCompact() {
        assertEquals("—", Fmt.duration(0));
        assertEquals("45s", Fmt.duration(45));
        assertEquals("2m 05s", Fmt.duration(125));
        assertEquals("1h 01m", Fmt.duration(3660));
        assertEquals("2d 03h", Fmt.duration(2 * 86400 + 3 * 3600 + 500));
    }

    @Test
    public void msUsesDashForUnknown() {
        assertEquals("—", Fmt.ms(-1));
        assertEquals("84 ms", Fmt.ms(84));
    }

    @Test
    public void clipKeepsShortStringsAndEllipsizesLongOnes() {
        assertEquals("abc", Fmt.clip("abc", 5));
        assertEquals("abc…", Fmt.clip("abcdef", 4));
        assertEquals("", Fmt.clip(null, 10));
    }

    @Test
    public void providerPrefersNameAndAsn() {
        assertEquals("AS13335 · Cloudflare, Inc.", Fmt.provider("Cloudflare, Inc.", "AS13335", "", "US"));
        assertEquals("—", Fmt.provider("", "", "", ""));
    }
}
