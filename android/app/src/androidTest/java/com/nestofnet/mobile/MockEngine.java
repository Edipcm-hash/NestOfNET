package com.nestofnet.mobile;

import java.io.BufferedReader;
import java.io.Closeable;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.OutputStream;
import java.net.InetAddress;
import java.net.ServerSocket;
import java.net.Socket;
import java.nio.charset.StandardCharsets;

/**
 * Tiny HTTP server that answers with the NestOfNET control API shapes. Runs on the device
 * loopback so the instrumentation tests exercise the real network stack and parser.
 */
final class MockEngine implements Closeable {

    private final ServerSocket server;
    private final Thread thread;
    private volatile boolean running = true;

    volatile String token = "test-token";
    volatile String lastAction = "";
    volatile boolean connected = true;
    final int port;

    MockEngine() throws IOException {
        server = new ServerSocket(0, 8, InetAddress.getByName("127.0.0.1"));
        port = server.getLocalPort();
        thread = new Thread(new Runnable() {
            @Override
            public void run() {
                acceptLoop();
            }
        });
        thread.setDaemon(true);
        thread.start();
    }

    private void acceptLoop() {
        while (running) {
            Socket client = null;
            try {
                client = server.accept();
                handle(client);
            } catch (IOException ignored) {
            } finally {
                if (client != null) {
                    try { client.close(); } catch (IOException ignored) { }
                }
            }
        }
    }

    private void handle(Socket client) throws IOException {
        client.setSoTimeout(5000);
        InputStream input = client.getInputStream();
        BufferedReader reader = new BufferedReader(new InputStreamReader(input, StandardCharsets.UTF_8));
        String requestLine = reader.readLine();
        if (requestLine == null) return;
        String[] parts = requestLine.split(" ");
        if (parts.length < 2) return;
        String method = parts[0];
        String path = parts[1];

        int contentLength = 0;
        String header;
        String requestToken = "";
        while ((header = reader.readLine()) != null && header.length() > 0) {
            int colon = header.indexOf(':');
            if (colon <= 0) continue;
            String name = header.substring(0, colon).trim();
            String value = header.substring(colon + 1).trim();
            if ("Content-Length".equalsIgnoreCase(name)) {
                try { contentLength = Integer.parseInt(value); } catch (NumberFormatException ignored) { }
            } else if ("X-Nest-Token".equalsIgnoreCase(name)) {
                requestToken = value;
            }
        }
        StringBuilder bodyBuilder = new StringBuilder();
        for (int i = 0; i < contentLength; i++) {
            int read = reader.read();
            if (read < 0) break;
            bodyBuilder.append((char) read);
        }
        String body = bodyBuilder.toString();

        if (path.startsWith("/v1/ping")) {
            respond(client, 200, "{\"app\":\"NestOfNET\",\"version\":\"2.0.0\",\"pid\":1}");
            return;
        }
        if (!token.equals(requestToken)) {
            respond(client, 401, "{\"ok\":false,\"error\":\"yetkisiz\"}");
            return;
        }

        if (path.startsWith("/v1/status")) {
            respond(client, 200, statusJson());
        } else if (path.startsWith("/v1/traffic")) {
            respond(client, 200, "{\"samples\":[{\"t\":1,\"down\":1024,\"up\":512},{\"t\":2,\"down\":2048,\"up\":1024}]}");
        } else if (path.startsWith("/v1/events")) {
            respond(client, 200, "{\"events\":[{\"seq\":1,\"time\":\"07:00:00\",\"kind\":\"connect\",\"text\":\"Connected\"}]}");
        } else if (path.startsWith("/v1/scope")) {
            respond(client, 200, "{\"version\":1,\"mode\":\"auto\",\"allApps\":false,\"profiles\":["
                    + "{\"id\":\"discord\",\"kind\":\"builtin\",\"name\":\"Discord\",\"enabled\":true,"
                    + "\"processNames\":[\"Discord.exe\"],\"pathRegexes\":[],\"domainSuffixes\":[\"discord.com\"]},"
                    + "{\"id\":\"browser\",\"kind\":\"browser\",\"name\":\"Browser\",\"enabled\":true,"
                    + "\"processNames\":[\"browser.exe\"],\"pathRegexes\":[],\"domainSuffixes\":[]}]}");
        } else if (path.startsWith("/v1/profiles")) {
            respond(client, 200, "{\"active\":\"default\",\"ssid\":\"TestNet\",\"profiles\":["
                    + "{\"id\":\"default\",\"name\":\"Default\",\"summary\":\"2 profiles\",\"ssids\":[],\"start\":\"\",\"end\":\"\"}]}");
        } else if (path.startsWith("/v1/logs")) {
            respond(client, 200, "{\"name\":\"engine\",\"lines\":[\"[ OK ] mock line 1\",\"[WARN] mock line 2\"]}");
        } else if (path.startsWith("/v1/command") && "POST".equals(method)) {
            String action = "";
            int index = body.indexOf("\"action\"");
            if (index >= 0) {
                int start = body.indexOf('"', body.indexOf(':', index) + 1) + 1;
                int end = body.indexOf('"', start);
                if (start > 0 && end > start) action = body.substring(start, end);
            }
            lastAction = action;
            if ("disconnect".equals(action)) connected = false;
            if ("connect".equals(action)) connected = true;
            respond(client, 200, "{\"ok\":true,\"message\":\"ok\"}");
        } else {
            respond(client, 404, "{\"ok\":false,\"error\":\"not found\"}");
        }
    }

    private String statusJson() {
        String state = connected ? "connected" : "disconnected";
        return "{\"app\":\"NestOfNET\",\"version\":\"2.0.0\",\"engineVersion\":\"2.0.0\","
                + "\"installed\":true,\"running\":" + connected + ",\"healthy\":" + connected + ","
                + "\"state\":\"" + state + "\",\"mode\":\"warp\",\"modeLabel\":\"WARP\",\"autoMode\":true,"
                + "\"endpoint\":{\"address\":\"162.159.192.2\",\"port\":2408,\"ms\":84},"
                + "\"publicIp\":\"" + (connected ? "104.28.249.207" : "") + "\","
                + "\"latency\":{\"ok\":true,\"ms\":" + (connected ? 84 : -1) + ",\"samples\":[80,84]},"
                + "\"traffic\":{\"rx\":1024,\"tx\":2048,\"rxBps\":2048,\"txBps\":1024,\"todayRx\":4096,\"todayTx\":8192},"
                + "\"tun\":{\"present\":" + connected + ",\"status\":\"" + (connected ? "Up" : "Down") + "\"},"
                + "\"dns\":{\"ok\":true,\"ms\":38},"
                + "\"host\":{\"running\":true,\"uptimeSec\":512,\"controlPort\":9098,\"lanAccess\":true,"
                + "\"lanAddress\":\"127.0.0.1\"},"
                + "\"service\":{\"installed\":true,\"running\":true},"
                + "\"engine\":{\"autoConnect\":true,\"autoFallback\":true,\"killSwitch\":true,\"lanAccess\":true},"
                + "\"leakGuard\":{\"armed\":" + connected + ",\"rules\":4},"
                + "\"provider\":{\"asn\":\"AS13335\",\"name\":\"Cloudflare, Inc.\",\"country\":\"US\"},"
                + "\"heal\":{\"repairs\":2},"
                + "\"scope\":{\"allApps\":false,\"profiles\":["
                + "{\"id\":\"discord\",\"kind\":\"builtin\",\"name\":\"Discord\",\"enabled\":true,\"processCount\":5,\"domainCount\":10},"
                + "{\"id\":\"browser\",\"kind\":\"browser\",\"name\":\"Browser\",\"enabled\":true,\"processCount\":1,\"domainCount\":0}],"
                + "\"browser\":{\"ok\":true,\"name\":\"Browser\",\"family\":\"browser\",\"exe\":\"x\"}}}";
    }

    private void respond(Socket client, int code, String json) throws IOException {
        byte[] bytes = json.getBytes(StandardCharsets.UTF_8);
        OutputStream out = client.getOutputStream();
        String statusLine = "HTTP/1.1 " + code + (code == 200 ? " OK" : " ERR") + "\r\n";
        out.write(statusLine.getBytes(StandardCharsets.UTF_8));
        out.write("Content-Type: application/json; charset=utf-8\r\n".getBytes(StandardCharsets.UTF_8));
        out.write(("Content-Length: " + bytes.length + "\r\n").getBytes(StandardCharsets.UTF_8));
        out.write("Connection: close\r\n\r\n".getBytes(StandardCharsets.UTF_8));
        out.write(bytes);
        out.flush();
    }

    @Override
    public void close() {
        running = false;
        try { server.close(); } catch (IOException ignored) { }
        try { thread.join(2000); } catch (InterruptedException ignored) { }
    }
}
