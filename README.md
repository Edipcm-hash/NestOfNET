# NestOfNET 2.0

**One nest, every connection.** WarpCord (the Discord tunnel) and NetCord (the browser
tunnel) are retired; thanks for their work. **NestOfNET** is now the only app: Discord, your
default browser and the apps you add share a single tunnel, while everything else keeps its
normal route.

Windows 10/11 (64-bit), administrator rights and an internet connection are enough.
**No PowerShell engine, no Python, no .NET SDK.** The data plane is the MIT-licensed
**Cable Engine**; `cable.exe` and the signed `wintun.dll` are embedded in the app.

![Overview](docs/ui-dashboard.png)

## New in v2.0

- **Windows service** — `NestOfNET` is managed by SCM with automatic start and 5/15/30 s
  recovery. Task Scheduler remains a fallback only.
- **Kill switch** — when the tunnel fails, scoped executables are blocked with Windows
  Firewall rules and unblocked when the tunnel is healthy again. The service also applies
  early protection during restart.
- **Profiles** — named scope profiles with automatic switching by Wi-Fi SSID and optional
  `HH:mm` time window. Switching restarts the tunnel with the new scope.
- **Persistent traffic history** — daily and per-app totals in `stats.json`, exposed by
  `/v1/stats`.
- **Endpoint memory** — per-network successful endpoints, EWMA latency and success counts in
  `endpoints.json`; every connect still probes live.
- **One file, zero downloads** — the engine, `cable.exe` and signed `wintun.dll` are
  embedded; no binary is downloaded during install.
- **UI** — Profiles page, kill-switch toggle, service status, seven-day traffic summary and
  refreshed Turkish/English text.

## Quick start

**Ready binaries:** [NestOfNET.exe](https://github.com/Edipcm-hash/NestOfNET/releases/latest/download/NestOfNET.exe)
· [single-file zip](https://github.com/Edipcm-hash/NestOfNET/releases/latest/download/NestOfNET-2.0.0-win64.zip)

1. Open `dist\NestOfNET.exe` (or `NestOfNET.bat`).
2. Press **Install & Connect**, accept UAC. The service is installed, Cable Engine prepared,
   a free WARP device registered if needed, endpoints probed and the working mode selected.
3. Refresh Discord and your browser tabs (**Ctrl+F5**).
4. Press **Disconnect** to stop. The service and data stay in place.

Alternative elevated install:

```powershell
powershell -ExecutionPolicy Bypass -File install.ps1
```

| What | File |
|---|---|
| UI + one-click | `dist\NestOfNET.exe` |
| Engine (console) | `dist\NestOfNET.Engine.exe` |
| Cable Engine | `dist\cable.exe` |
| TUN driver | `dist\wintun.dll` |
| Install / uninstall | `install.ps1` / `uninstall.ps1` |
| Status / repair / remove | `durum.bat` / `onar.bat` / `kaldir.bat` |

## Interface

| Scope | Profiles |
|---|---|
| ![Scope](docs/ui-scope.png) | ![Profiles](docs/ui-profiles.png) |

| Network | Settings |
|---|---|
| ![Network](docs/ui-network.png) | ![Settings](docs/ui-settings.png) |

- **Overview** — status orb, primary action, latency/down/up/exit IP, 60-second traffic
  graph, seven-day summary, scope and live events.
- **Scope** — Discord, the default browser and custom apps; toggle each one.
- **Profiles** — save the current scope as a profile, select one, automatic SSID/time
  switching.
- **Network** — Automatic/WARP/DPI, endpoint test and memory, TUN/DNS/fragmenter details.
- **Logs** — Engine / Tunnel / Fragmenter / Guardian tabs, search, copy.
- **Settings** — language, connect at startup, fallback engine, kill switch, tray,
  notifications, service status, shortcut, diagnostics bundle, update check.
- **Shut Down and Reset** — the red button in Settings → Danger Zone removes the service,
  TUN adapter, routes, firewall/kill-switch rules, tasks and all NestOfNET data. NestOfNET
  remains the only app. The application folder (`dist`) is not deleted.

`Ctrl+K` opens the command palette, `Ctrl+,` settings, `F5` refreshes.

## Modes

| Mode | When | IP hidden | Scope |
|---|---|---|---|
| `warp` | Cloudflare WARP carries TLS | Yes | TCP + UDP of selected processes |
| `dpi` | WARP blocked (Superonline etc.) | No | TCP of selected processes; TLS ClientHello fragmented |
| `auto` | Default | Depends | Probes endpoints, falls back to DPI |

DPI rewrites the TLS ClientHello into two TLS records (allowed by RFC 8446), so filters
cannot see the complete SNI. DNS is resolved through the tunnel with DoH. DPI does not hide
the IP; use WARP when privacy matters.

## Service and data

| Path | Content |
|---|---|
| `C:\ProgramData\NestOfNET` | All data, engine, Cable Engine, wintun |
| `NestOfNET` | Windows service (LocalSystem, automatic) |
| `config.json`, `scope.json`, `profiles.json` | Settings, scope, profiles |
| `leak-guard.json`, `endpoints.json` | Kill-switch rules, endpoint memory |
| `stats.json`, `events.jsonl` | Traffic history, events |
| `host.log`, `tunnel.log` | Logs |
| `127.0.0.1:9098` | Local control API (token protected) |

```powershell
sc.exe query NestOfNET
Start-Service NestOfNET
Stop-Service NestOfNET
dist\NestOfNET.Engine.exe --service-status --json
dist\NestOfNET.Engine.exe --leak-status --json
```

## Profiles

- **Default** — the current scope.
- **Save** — turns the current scope into a new profile.
- **Automatic** — adds the current SSID to the active profile, optionally limited by an
  `HH:mm` start/end window.
- Switching profiles restarts the tunnel with the new scope.

## Android app

`android/` contains the NestOfNET mobile client: the same dashboard, scope, profiles, logs
and settings on the phone, driving the Windows tunnel over the local control API. It is not
a standalone Android VPN.

```powershell
powershell -ExecutionPolicy Bypass -File android\build.ps1 -Release
```

APK: `dist\android\NestOfNET-Mobile-1.0.0.apk`. On the PC enable **Settings → Phone → LAN
access**, copy the address and token, then enter them in the phone's Settings. USB mode uses
`adb reverse tcp:9098 tcp:9098` with `127.0.0.1`. See [android/README.md](android/README.md).

## Known limits

- **No code signing** in this release. Smart App Control / SmartScreen may warn about an
  unsigned binary; signing all binaries is a later distribution task.
- **No MASQUE.** v2.0 uses Cable Engine's WireGuard data plane. Cloudflare is moving to
  MASQUE; a MASQUE transport is a v2.1 research item. DPI remains the fallback when WARP is
  blocked.
- **.NET Framework 4.8** is retained; a .NET 10 migration is a separate version decision.
- **Kill switch is application-level.** System DNS blocking needs a WFP-based DNS lock
  (v2.1). In `allApps` mode only known paths are protected rather than every process.
- **No standalone Android tunnel.** The Android app in `android/` is a mobile client for
  the Windows tunnel (dashboard, scope, profiles, logs, settings). It does not carry the
  phone's own traffic; a VpnService-based tunnel is a separate release decision.
- Two automatic-route TUNs cannot run at once; NestOfNET takes over.

## Development

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1 -Smoke
powershell -ExecutionPolicy Bypass -File test\run-all.ps1
powershell -ExecutionPolicy Bypass -File test\perf.ps1
powershell -ExecutionPolicy Bypass -File android\build.ps1 -Release
powershell -ExecutionPolicy Bypass -File test\android-matrix.ps1
```

- `engine/src` — NestCore (C# 5, .NET Framework 4.8)
- `cable-engine/src` — MIT Cable Engine (WireGuard, TCP/UDP, DPI, DNS)
- `gui/src` — WPF UI (runtime XAML)
- `build.ps1` — Cable Engine + engine + UI, embedded binaries
- `test/run-all.ps1` — contract tests
- `test/perf.ps1` — measurement harness (selftests, GUI startup, AEAD, DNS cache,
  `/v1/status` p95; `-Strict` for thresholds)

License: MIT. Cable Engine is MIT; the signed wintun binary is distributed under its
permissive license.

