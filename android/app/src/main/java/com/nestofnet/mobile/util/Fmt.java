package com.nestofnet.mobile.util;

import java.util.Locale;

/** Formatting helpers shared by the UI and the tests. Mirrors gui/src/Format.cs. */
public final class Fmt {

    private Fmt() {
    }

    public static String bytes(long bytes) {
        if (bytes < 0) return "—";
        if (bytes < 1024) return bytes + " B";
        double value = bytes;
        String[] units = new String[] { "KB", "MB", "GB", "TB" };
        for (int i = 0; i < units.length; i++) {
            value /= 1024.0;
            if (value < 1024 || i == units.length - 1) {
                if (value >= 100) return String.format(Locale.US, "%.0f %s", value, units[i]);
                if (value >= 10) return String.format(Locale.US, "%.1f %s", value, units[i]);
                return String.format(Locale.US, "%.2f %s", value, units[i]);
            }
        }
        return bytes + " B";
    }

    public static String rate(long bytesPerSecond) {
        return bytes(bytesPerSecond) + "/s";
    }

    /**
     * Compact duration: 45s, 12m 05s, 2h 14m, 3d 04h. Latin unit letters keep the value
     * readable in both the Turkish and English UI and easy to assert in unit tests.
     */
    public static String duration(long seconds) {
        if (seconds <= 0) return "—";
        long days = seconds / 86400;
        long hours = (seconds % 86400) / 3600;
        long minutes = (seconds % 3600) / 60;
        long secs = seconds % 60;
        if (days > 0) return days + "d " + two(hours) + "h";
        if (hours > 0) return hours + "h " + two(minutes) + "m";
        if (minutes > 0) return minutes + "m " + two(secs) + "s";
        return secs + "s";
    }

    public static String ms(int milliseconds) {
        return milliseconds > 0 ? milliseconds + " ms" : "—";
    }

    public static String clip(String value, int length) {
        if (value == null || value.length() == 0) return "";
        if (value.length() <= length) return value;
        return value.substring(0, Math.max(0, length - 1)) + "…";
    }

    public static String provider(String name, String asn, String org, String country) {
        String label = name;
        if (label == null || label.length() == 0) label = org;
        if (label == null || label.length() == 0) label = country;
        if (label == null || label.length() == 0) return "—";
        if (asn != null && asn.length() > 0) return asn + " · " + clip(label, 26);
        return clip(label, 30);
    }

    public static String twoDigits(long value) {
        return two(value);
    }

    private static String two(long value) {
        return value < 10 ? "0" + value : String.valueOf(value);
    }
}
