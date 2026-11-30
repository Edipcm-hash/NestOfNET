# NestOfNET — with Cable Engine

[![release](https://img.shields.io/github/v/release/Edipcm-hash/NestOfNET)](https://github.com/Edipcm-hash/NestOfNET/releases/latest) [![license](https://img.shields.io/github/license/Edipcm-hash/NestOfNET)](LICENSE)

**English** | **[Türkçe](README.tr.md)**

**One nest, every connection.** WarpCord (the Discord tunnel) and NetCord (the browser
tunnel) are now one application: Discord, your default browser and the apps you add share
a single tunnel, while everything else keeps its normal route.

Windows 10/11 (64-bit), administrator rights and an internet connection are enough.
**No PowerShell engine, no Python, no .NET SDK.** The engine is a persistent, compiled C#
supervisor.

![Overview](docs/ui-en.png)

## Why a new application?

The two older apps did the same job in two places: WarpCord tunneled only Discord, NetCord
tunneled only the browser, and the two could not run at the same time. NestOfNET merges
them into one scope model and rewrites the control plane:

- **One click, one tunnel** — Discord + browser + your own apps; no competing tasks.
- **NestCore** — a compiled C# engine instead of PowerShell; one-second live status, a
  process watchdog, automatic restarts and WARP→DPI fallback.
- **New interface** — not the old terminal themes: aurora colours, glass cards, a drawn
  status orb, a live traffic graph, a command palette and five pages.
- **One install, one data directory** — `C:\ProgramData\NestOfNET`; WarpCord/NetCord data is
  read, their scheduled tasks are paused while NestOfNET runs and re-enabled on disconnect.
  None of their data is deleted.

## Quick start

**Ready binaries:** [NestOfNET.exe](https://github.com/Edipcm-hash/NestOfNET/releases/latest/download/NestOfNET.exe) · [single-file zip](https://github.com/Edipcm-hash/NestOfNET/releases/latest/download/NestOfNET-1.0.0-win64.zip)

1. Open `dist\NestOfNET.exe` (or `NestOfNET.bat`).
2. Press **Install & Connect**, accept the UAC prompt. The engine prepares its binaries,
   registers a free WARP device (or adopts the one from an older install), probes endpoints
   and selects the working mode.
3. Refresh Discord and your browser tabs (**Ctrl+F5**).
4. Press **Disconnect** to stop. The installation stays in place; one click brings it back.

| What | File |
|---|---|
| UI + one-click | `dist\NestOfNET.exe` |
| Engine (console) | `dist\NestOfNET.Engine.exe` |
| Status / Repair / Uninstall | `durum.bat` / `onar.bat` / `kaldir.bat` |
| Browser detection | `tespit.bat` |

## Interface

| Scope | Network |
|---|---|
| ![Scope](docs/ui-scope.png) | ![Network](docs/ui-network.png) |

| Logs | Settings |
|---|---|
| ![Logs](docs/ui-logs.png) | ![Settings](docs/ui-settings.png) |

- **Overview** — status orb, one primary button, latency/download/upload/exit IP, a 60-second
  traffic chart, provider, scope summary and a live event timeline.
- **Scope** — Discord, the default browser (with its real icon) and custom apps; toggle each
  one, add an app from a file, re-detect the browser, or tunnel everything.
- **Network** — Automatic/WARP/DPI mode, endpoint test, TUN/DNS/fragmenter details and
  diagnostics.
- **Logs** — Engine / Tunnel / Fragmenter / Guardian tabs, search, copy, clear.
- **Settings** — language (Türkçe/English), connect at startup, automatic fallback engine,
  tray, notifications, Start menu shortcut, data folder, reset counters, diagnostics bundle
  and update check.

`Ctrl+K` opens the command palette, `Ctrl+,` opens settings, `F5` refreshes. The tray icon
carries the state colour; closing the window minimises to the tray (can be disabled).

## Two engines, one scope

| Mode | When | IP hidden | Scope |
|---|---|---|---|
| `warp` | Cloudflare WARP carries TLS | Yes | TCP + UDP of the selected processes |
| `dpi` | WARP is blocked (Superonline etc.) | No | TCP of the selected processes; the TLS ClientHello is fragmented |
| `auto` | Default | Depends | Probes whether endpoints really carry TLS, falls back to DPI if not |

DPI splits the TLS handshake across multiple TLS records (RFC 8446 allows this), so a DPI
box cannot see `discord.com` in a single record. No driver is required and the IP is not
hidden. QUIC (UDP/443) cannot traverse the local proxy, so browsers fall back to TCP.

In WARP mode the engine's own latency/IP probes also travel through the tunnel: a loopback
mixed inbound called `diag-in` resolves through tunnel-side DoH, so a poisoned system DNS
cannot make a healthy tunnel look broken.

## Engine (NestCore)

```
NestOfNET.Engine.exe --host
  ├─ control API 127.0.0.1:9098   (loopback only, token-protected)
  ├─ sing-box 1.14.4              (TUN + WireGuard / fragmenter)
  ├─ fragmenter                   (same exe --frag)
  ├─ 2s watchdog: process/TUN/DNS/API, restarts, WARP→DPI fallback
  ├─ Clash API: live traffic, top 5 processes
  └─ state.json + events.jsonl + stats.json
```

| Old apps | NestOfNET |
|---|---|
| PowerShell 5.1, a new process per call | compiled C# engine, one persistent host |
| `status.ps1` per poll (~300–900 ms) | HTTP `/v1/status` (< 5 ms) |
| UAC on every action | UAC only at install; later actions are host commands |
| 5-minute scheduled repair | 2-second watchdog + 5-minute guard task |
| `warp-frag.exe` compiled at install | fragmenter lives inside the engine, no compiler needed |

Scheduled tasks: `NestOfNETHost` (at startup, SYSTEM) and `NestOfNETGuard` (every 5
minutes). Before those are installed, WarpCord (`DiscordOnlyTunnel`, `WarpCordFrag`,
`WarpCordHeal`) and NetCord (`NetCordTunnel`, `NetCordFrag`, `NetCordHeal`) tasks are paused;
they are re-enabled on disconnect and uninstall. Their data folders are never modified.

Detailed contract: [ARCHITECTURE.md](ARCHITECTURE.md).

## Command line

```bat
NestOfNET.exe                                  :: UI
NestOfNET.exe --render ui.png --page dashboard --demo
NestOfNET.exe --smoke | --selftest
NestOfNET.exe --exec status|connect|disconnect|repair

NestOfNET.Engine.exe --connect --mode auto|warp|dpi [--dry-run]
NestOfNET.Engine.exe --disconnect|--repair|--status|--uninstall [--json]
NestOfNET.Engine.exe --detect [--json] | --diagnose [--json] | --test-endpoints
NestOfNET.Engine.exe --selftest | --version
```

Exit codes: `0` ok · `2` usage · `3` administrator required · `4` no browser · `5`
download/build · `6` config · `7` runtime · `8` already running · `9` not installed.

Control API (used by the UI and automation):

| | |
|---|---|
| `GET /v1/status` | full status snapshot |
| `GET /v1/scope` | editable scope |
| `GET /v1/traffic` | 60 seconds of traffic samples |
| `GET /v1/events?after=N` | event stream |
| `GET /v1/logs?name=host\|tunnel\|frag\|guard` | log tail |
| `POST /v1/command` | connect / disconnect / repair / set-mode / set-scope / diagnose / test-endpoints / clear-stats / set-settings / shutdown |

## Verification

On this machine (Windows 11 25H2, Brave, Turkish ISP line):

- Engine `--selftest`: **72/72** (JSON, X25519 RFC 7748 vectors, scope, config, TLS
  fragmentation, endpoint ordering, settings).
- UI `--selftest`: **29/29**; smoke test: **0**.
- Contract tests: **28/28**.
- `--connect --mode dpi`: TUN `NestOfNET` Up, Discord API **~90 ms** through the tunnel,
  exit IP is the real line (DPI does not hide the IP).
- `--connect --mode auto`: WARP endpoint **162.159.192.2:2408**, Discord **78 ms**, exit IP
  **104.28.249.207** (Cloudflare); the WARP account was adopted from the old install.
- Watchdog: the `sing-box` process was killed → restarted within one second, the tunnel
  stayed **connected/healthy**, and a repair event was written to `events.jsonl`.
- WarpCord tasks became `Disabled` while connected and `Running` again after
  disconnect/uninstall.

## Files

| File | Purpose |
|---|---|
| `dist\NestOfNET.exe` | UI — one file, carries the engine inside |
| `dist\NestOfNET.Engine.exe` | NestCore console engine |
| `engine\src\*.cs` | Engine: JSON, X25519/WARP, scope, config, supervisor, frag, diagnostics |
| `gui\src\*.cs`, `*.xaml` | WPF interface (runtime XAML, custom-drawn controls) |
| `build.ps1` | Build + selftest + smoke + render |
| `test\` | Contract/regression tests (PowerShell) |
| `docs\` | Screenshots |

System touch points: `C:\ProgramData\NestOfNET` (binaries, config, logs), the
`NestOfNETHost` and `NestOfNETGuard` tasks, the `NestOfNET` TUN adapter and firewall rules.
System DNS is not changed; DPI mode resolves through tunnel-side DoH.

## Build

The C# compiler that ships with Windows is enough (signing: `build.ps1 -Certificate ...`):

```bat
powershell -ExecutionPolicy Bypass -File build.ps1 -Smoke
powershell -ExecutionPolicy Bypass -File build.ps1 -Render docs
```

## Limitations

- Smart App Control may block unsigned `sing-box.exe` / engine binaries; signing is the
  permanent fix.
- DPI mode does not hide your IP; WARP exits through Cloudflare and some services reject
  that IP.
- Changing the default browser requires a re-detect.
- Two auto-route TUN devices cannot coexist; NestOfNET takes over from the older apps.

## Disclaimer

Built for personal use; use it at your own risk and in compliance with the laws where you
are. Not affiliated with Discord, Cloudflare or Brave/Google/Mozilla. WARP is a free
Cloudflare service with no availability guarantee. MIT licensed.


