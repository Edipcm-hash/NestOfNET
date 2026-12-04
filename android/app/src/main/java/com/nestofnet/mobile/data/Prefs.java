package com.nestofnet.mobile.data;

import android.content.Context;
import android.content.SharedPreferences;

import java.util.Locale;

/** Small persisted settings store (connection, language, refresh interval). */
public final class Prefs {

    public static final String FILE = "nest_settings";
    private static final String KEY_HOST = "host";
    private static final String KEY_PORT = "port";
    private static final String KEY_TOKEN = "token";
    private static final String KEY_LANG = "lang";
    private static final String KEY_INTERVAL = "interval";
    private static final String KEY_DEMO = "demo";
    private static final String KEY_PAGE = "page";

    private final SharedPreferences prefs;

    public Prefs(Context context) {
        prefs = context.getApplicationContext().getSharedPreferences(FILE, Context.MODE_PRIVATE);
    }

    /** Language resolution that also works from {@code attachBaseContext}. */
    public static String languageOf(Context context) {
        SharedPreferences store = context.getSharedPreferences(FILE, Context.MODE_PRIVATE);
        String value = store.getString(KEY_LANG, null);
        if (value != null && value.length() > 0) return value;
        String system = Locale.getDefault().getLanguage();
        return "tr".equals(system) ? "tr" : "en";
    }

    public String host() {
        return prefs.getString(KEY_HOST, "");
    }

    public int port() {
        return prefs.getInt(KEY_PORT, 9098);
    }

    public String token() {
        return prefs.getString(KEY_TOKEN, "");
    }

    public void saveConnection(String host, int port, String token) {
        prefs.edit()
                .putString(KEY_HOST, host == null ? "" : host.trim())
                .putInt(KEY_PORT, port > 0 && port <= 65535 ? port : 9098)
                .putString(KEY_TOKEN, token == null ? "" : token.trim())
                .apply();
    }

    public boolean configured() {
        return host().trim().length() > 0;
    }

    public boolean demo() {
        return prefs.getBoolean(KEY_DEMO, false);
    }

    public void setDemo(boolean demo) {
        prefs.edit().putBoolean(KEY_DEMO, demo).apply();
    }

    public int intervalSeconds() {
        int value = prefs.getInt(KEY_INTERVAL, 2);
        return value < 1 ? 2 : value;
    }

    public void setIntervalSeconds(int seconds) {
        prefs.edit().putInt(KEY_INTERVAL, seconds < 1 ? 2 : seconds).apply();
    }

    public String language() {
        String value = prefs.getString(KEY_LANG, null);
        if (value != null && value.length() > 0) return value;
        String system = Locale.getDefault().getLanguage();
        return "tr".equals(system) ? "tr" : "en";
    }

    public void setLanguage(String language) {
        prefs.edit().putString(KEY_LANG, "tr".equals(language) ? "tr" : "en").apply();
    }

    public String lastPage() {
        return prefs.getString(KEY_PAGE, "dashboard");
    }

    public void setLastPage(String page) {
        prefs.edit().putString(KEY_PAGE, page == null ? "dashboard" : page).apply();
    }
}
