package com.nestofnet.mobile.net;

import org.json.JSONException;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;
import java.util.Iterator;

/**
 * Client for the NestOfNET Windows control API (127.0.0.1:9098 by default).
 *
 * <p>The API is HTTP + {@code X-Nest-Token}; over USB the phone reaches the PC through
 * {@code adb reverse tcp:9098 tcp:9098}, over Wi-Fi through the mobile-access helper on the
 * PC. Every call is synchronous and must run on a worker thread.
 */
public final class EngineClient {

    public static final int DEFAULT_PORT = 9098;
    private static final int CONNECT_TIMEOUT_MS = 4000;
    private static final int READ_TIMEOUT_MS = 8000;
    private static final int COMMAND_TIMEOUT_MS = 120000;

    private final String baseUrl;
    private final String token;

    public EngineClient(String host, int port, String token) {
        this.baseUrl = "http://" + normalizeHost(host) + ":" + safePort(port);
        this.token = token == null ? "" : token.trim();
    }

    public String baseUrl() {
        return baseUrl;
    }

    public JSONObject status() throws IOException {
        return get("/v1/status");
    }

    public JSONObject scope() throws IOException {
        return get("/v1/scope");
    }

    public JSONObject profiles() throws IOException {
        return get("/v1/profiles");
    }

    public JSONObject traffic() throws IOException {
        return get("/v1/traffic");
    }

    public JSONObject events(int after) throws IOException {
        return get("/v1/events?after=" + Math.max(0, after));
    }

    public JSONObject logs(String name, int tail) throws IOException {
        return get("/v1/logs?name=" + encode(name) + "&tail=" + Math.max(20, Math.min(2000, tail)));
    }

    public JSONObject command(String action, JSONObject extra) throws IOException {
        JSONObject body = new JSONObject();
        try {
            body.put("action", action);
            if (extra != null) {
                Iterator<String> keys = extra.keys();
                while (keys.hasNext()) {
                    String key = keys.next();
                    body.put(key, extra.get(key));
                }
            }
        } catch (JSONException ex) {
            throw new EngineException("istek oluşturulamadı", ex);
        }
        return request("POST", "/v1/command", body, COMMAND_TIMEOUT_MS);
    }

    public JSONObject get(String path) throws IOException {
        return request("GET", path, null, READ_TIMEOUT_MS);
    }

    /** Cheap reachability check used by the settings screen. */
    public boolean ping() {
        try {
            request("GET", "/v1/ping", null, CONNECT_TIMEOUT_MS);
            return true;
        } catch (IOException ex) {
            return false;
        }
    }

    private JSONObject request(String method, String path, JSONObject body, int readTimeout) throws IOException {
        HttpURLConnection connection = null;
        try {
            URL url = new URL(baseUrl + path);
            connection = (HttpURLConnection) url.openConnection();
            connection.setRequestMethod(method);
            connection.setConnectTimeout(CONNECT_TIMEOUT_MS);
            connection.setReadTimeout(readTimeout);
            connection.setRequestProperty("Accept", "application/json");
            if (token.length() > 0) connection.setRequestProperty("X-Nest-Token", token);
            connection.setUseCaches(false);
            if (body != null) {
                byte[] payload = body.toString().getBytes(StandardCharsets.UTF_8);
                connection.setDoOutput(true);
                connection.setRequestProperty("Content-Type", "application/json; charset=utf-8");
                connection.setFixedLengthStreamingMode(payload.length);
                OutputStream stream = connection.getOutputStream();
                try {
                    stream.write(payload);
                } finally {
                    closeQuietly(stream);
                }
            }
            int code = connection.getResponseCode();
            InputStream input = code >= 400 ? connection.getErrorStream() : connection.getInputStream();
            String text = input == null ? "" : readAll(input);
            JSONObject json = null;
            if (text.length() > 0) {
                try {
                    json = new JSONObject(text);
                } catch (JSONException ignored) {
                    json = null;
                }
            }
            if (code >= 400) {
                String message = json == null ? null : json.optString("error", null);
                if (message == null || message.length() == 0) {
                    if (code == 401) message = "yetkisiz jeton";
                    else message = "HTTP " + code;
                }
                throw new EngineException(code, message);
            }
            if (json == null) throw new EngineException("geçersiz JSON yanıtı", null);
            return json;
        } catch (EngineException ex) {
            throw ex;
        } catch (IOException ex) {
            throw new EngineException("bağlantı kurulamadı: " + ex.getMessage(), ex);
        } finally {
            if (connection != null) connection.disconnect();
        }
    }

    private static String readAll(InputStream input) throws IOException {
        try {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] buffer = new byte[8192];
            int read;
            while ((read = input.read(buffer)) > 0) out.write(buffer, 0, read);
            return new String(out.toByteArray(), StandardCharsets.UTF_8);
        } finally {
            closeQuietly(input);
        }
    }

    private static void closeQuietly(java.io.Closeable closeable) {
        try {
            if (closeable != null) closeable.close();
        } catch (IOException ignored) {
        }
    }

    public static String normalizeHost(String host) {
        if (host == null) return "";
        String value = host.trim();
        if (value.startsWith("http://")) value = value.substring(7);
        if (value.startsWith("https://")) value = value.substring(8);
        int slash = value.indexOf('/');
        if (slash >= 0) value = value.substring(0, slash);
        // A pasted "192.168.1.10:9098" belongs in the host field too; the port field wins.
        int colon = value.lastIndexOf(':');
        if (colon > 0 && colon < value.length() - 1) {
            String tail = value.substring(colon + 1);
            if (tail.matches("\\d{1,5}")) value = value.substring(0, colon);
        }
        return value;
    }

    private static int safePort(int port) {
        return port > 0 && port <= 65535 ? port : DEFAULT_PORT;
    }

    private static String encode(String value) {
        try {
            return URLEncoder.encode(value == null ? "" : value, "UTF-8");
        } catch (Exception ex) {
            return "";
        }
    }

    /** Builds the URL the app will call; exposed for unit tests. */
    public static String buildUrl(String host, int port, String path) {
        return "http://" + normalizeHost(host) + ":" + safePort(port) + (path == null ? "" : path);
    }
}
