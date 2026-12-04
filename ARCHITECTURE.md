# NestOfNET 2.0 — architecture and build contract

**NestOfNET** is the single application that succeeded WarpCord and NetCord; thanks to both
for their work. One app, one engine, one scope model: Discord, the default browser and any
app the user adds share a single tunnel, while everything else keeps the normal route.

- Product name: **NestOfNET**, tagline *Tek yuva, tüm bağlantılar*.
- Version: **2.0.0**.
- Runtime: Windows 10 1809+/11 x64, .NET Framework 4.8 (inbox), no .NET SDK, no NuGet,
  no MSBuild, no Python, no PowerShell script engine at run time.
- Data plane: **Cable Engine** (MIT), compiled from `cable-engine/src` into
  `dist\cable.exe` and embedded in `NestOfNET.Engine.exe` together with `wintun.dll`.
- Control plane: **NestCore** host in `NestOfNET.Engine.exe`; Windows service owns it.
- UI: WPF, runtime XAML, embedded engine fallback.

## 1. Layers

```
SCM
 └─ NestOfNET service (NestOfNET.Engine.exe --service, LocalSystem)
      ├─ NestCore host (Supervisor)
      │    ├─ Cable Engine host (cable.exe --host, loopback API)
      │    ├─ Windows Firewall kill switch (LeakGuard)
      │    ├─ profiles / endpoint memory / stats
      │    └─ endpoint probing + health / fallback
      ├─ HTTP control API 127.0.0.1:9098 (token)
      └─ state.json / events.jsonl / logs

NestOfNET.exe (WPF, user session)
      └─ HTTP control client, tray, render/smoke/selftest modes

NestOfNET Mobile (Android, android/)
      └─ HTTP control client over LAN/USB (X-Nest-Token header)
```

NestCore never embeds a proxy core in-process; `cable.exe` is a child process so a crash
can be restarted without losing the UI or the service.

## 2. Service model

- Service name: `NestOfNET`, display name `NestOfNET Tunnel`, `LocalSystem`, automatic.
- Install: `sc create ... binPath= "...\NestOfNET.Engine.exe" --service`.
- Recovery: restart after 5 s, 15 s, 30 s; reset after one day.
- `OnStart` starts a host thread with boot mode; `OnStop` requests shutdown, waits for
  cleanup, then disarms kill-switch rules and restores old app tasks.
- The old `NestOfNETHost` / `NestOfNETGuard` scheduled tasks are removed when the service is
  installed and remain only as a fallback when SCM registration fails.
- UAC is required only to install/repair/uninstall; normal connect/disconnect are service
  commands through the loopback API.

## 3. Runtime paths

| Thing | Value |
|---|---|
| Data directory | `C:\ProgramData\NestOfNET` |
| Settings/cache | `%LOCALAPPDATA%\NestOfNET` (`ui.json`, `crash.log`, `engine\<ver>\`) |
| Portable mode | `portable.txt` next to the exe → data in `<exe dir>\data` |
| TUN adapter | `NestOfNET` |
| Service | `NestOfNET` |
| Cable Engine / wintun | `<data>\cable.exe`, `<data>\wintun.dll` |
| Config / account / scope | `<data>\config.json`, `account.json`, `scope.json` |
| Profiles / stats / endpoints | `<data>\profiles.json`, `stats.json`, `endpoints.json` |
| Kill switch | `<data>\leak-guard.json` |
| Runtime state | `<data>\state.json`, `<data>\control.token` |
| Logs | `host.log`, `tunnel.log`, `frag.log`, `guard.log`, `events.jsonl` |
| Control API | `http://127.0.0.1:9098/v1/...` (loopback; LAN when enabled) (`X-Nest-Token`) |

`state.json` is written atomically; `control.token` is regenerated on every host start and
ACL-granted to Users so the unelevated GUI can read it.

## 4. Engine CLI

```
NestOfNET.Engine.exe --service
NestOfNET.Engine.exe --install-service | --uninstall-service | --service-status [--json]
NestOfNET.Engine.exe --host [--boot]
NestOfNET.Engine.exe --connect [--mode auto|warp|dpi] [--dry-run] [--json]
                              [--force-account] [--endpoint IP:PORT] [--scope <file>]
NestOfNET.Engine.exe --disconnect|--repair|--status|--uninstall [--json]
NestOfNET.Engine.exe --purge [--json]   (service + TUN + firewall + all data)
NestOfNET.Engine.exe --detect [--json] [--list] [--exe <path>]
NestOfNET.Engine.exe --diagnose [--json] [--bundle <zip>]
NestOfNET.Engine.exe --test-endpoints [--json]
NestOfNET.Engine.exe --leak-arm|--leak-disarm|--leak-status [--json]
NestOfNET.Engine.exe --guard
NestOfNET.Engine.exe --frag --port <n> [--log <file>] [--mode tlsrec|tlsrec3] [--delay ms]
NestOfNET.Engine.exe --selftest | --version
```

Actions touching the system self-elevate with `runas` unless `--no-elevate`; `--status`,
`--detect`, `--selftest`, `--version`, `--service-status` and `--leak-status` never do.
Exit codes: `0` ok, `2` usage, `3` admin, `4` no browser, `5` binary/engine, `6` config,
`7` runtime/health, `8` already running, `9` not installed.

`--connect --dry-run` builds the Cable-compatible config, runs `cable.exe check` in a temp
directory and changes nothing.

## 5. Control API

- `GET /v1/status` — full snapshot (state, mode, traffic, scope, host, service, kill switch,
  endpoints).
- `GET /v1/scope`, `GET /v1/profiles`, `GET /v1/stats`, `GET /v1/endpoints`.
- `GET /v1/traffic`, `GET /v1/events?after=`, `GET /v1/logs?name=&tail=`.
- `POST /v1/command` — `connect`, `disconnect`, `repair`, `reconnect`, `set-mode`,
  `set-scope`, `set-profile`, `save-profile`, `delete-profile`, `set-profile-auto`,
  `set-settings`, `test-endpoints`, `diagnose`, `clear-stats`, `shutdown`.

All routes except `/v1/ping` require `X-Nest-Token`; the listener binds loopback only.

## 6. Profiles and stats

- `profiles.json` holds named `ScopeConfig` snapshots, the active id, SSID list and
  optional start/end time.
- `ProfileBook.Match` chooses a profile when the current SSID matches and the local time is
  in its window; a switch saves `scope.json` and restarts the tunnel when connected.
- `stats.json` stores `date`, today's rx/tx, 30-day history and per-app totals.
- `endpoints.json` stores per-network endpoint EWMA/success/failure; endpoint selection
  still probes live every connect.

## 7. Kill switch

`LeakGuard` resolves the scoped executable paths (profile exe plus running process paths),
adds outbound `netsh advfirewall` block rules, and records their names in
`leak-guard.json`. `Disarm` deletes exactly those rules.

- Armed before connect/auto-connect and by the service at startup when auto-connect and
  kill switch are enabled.
- Disarmed as soon as the tunnel health probe succeeds, and on clean disconnect/stop.
- If the host dies, the service restarts and arms again before the next tunnel; this is a
  best-effort fail-closed window, not a kernel-level guarantee.
- System DNS is not globally blocked in v2.0 (WFP DNS lock is a later item); scoped app
  traffic is blocked at the process/path level.

## 8. Build and tests

`build.ps1`:
1. compiles `cable-engine/src/**/*.cs` to `dist\cable.exe`;
2. compiles `engine/src/*.cs` to `dist\NestOfNET.Engine.exe` with `/resource` entries for
   `cable.exe` and `wintun.dll`;
3. compiles `gui/src/*.cs` + embedded XAML to `dist\NestOfNET.exe` with the engine as a
   fallback resource;
4. optionally runs selftests/smoke/render and copies assets.

`test/run-all.ps1` checks binaries, Cable Engine and NestCore selftests, GUI selftest/smoke,
browser/status JSON, Cable dry-run, scope/config markers and docs screenshots.
`test/perf.ps1` measures build sizes, selftest and startup times, AEAD throughput, DNS
cache/single-flight and `/v1/status` p95; `-Strict` turns the targets into exit codes.

## 9. Known limits

- No code signing (per v2 scope).
- No MASQUE; Cable Engine is WireGuard-only, DPI is the blocked-WARP fallback.
- .NET Framework 4.8 retained; .NET 10 migration is a separate decision.
- Application-level kill switch; no WFP kernel callout.
- Windows data plane. The Android client in `android/` manages the Windows tunnel over the
  control API; an on-device Android tunnel (VpnService) is out of scope for v2.

## 10. Android client

`android/` is a Gradle project (Java 17, minSdk 24, targetSdk 36) with the same visual
identity as the desktop app. It talks to the control API only; no tunnel code runs on the
phone.

- **Connection** — `Settings` stores host/port/token. LAN mode is opt-in on the PC
  (`Settings → Phone`, `--host --lan`, `engine.json` `lanAccess`): the `HttpListener` is
  rebuilt in place, a private-profile firewall rule for 9098/TCP is added, and every request
  still needs the per-start token. USB mode is `adb reverse tcp:9098 tcp:9098` with
  `127.0.0.1`.
- **Screens** — dashboard, scope, profiles, logs, settings; polling is a single-thread
  executor, 1/2/5/10 s interval, paused in the background.
- **Writes** — `connect`, `disconnect`, `repair`, `reconnect`, `set-mode`, `set-scope`,
  `set-profile`, `save-profile`, `delete-profile`. Scope edits post the whole document back,
  so process/path/domain rules set on the PC are preserved.
- **Demo mode** — a stateful fake engine (`data/DemoData`) drives every screen without a PC;
  the instrumentation tests also run a real on-device HTTP mock to exercise parsing and
  commands.
- **Tests** — `app/src/test` (JVM) and `app/src/androidTest` (Espresso); `test/android-matrix.ps1`
  runs them on API 24/30/34/35/36 phone and tablet AVDs and records scores plus screenshots.

Android is still not a standalone VPN: an on-device tunnel would need a VpnService data plane
(and its own TCP/IP + DPI work), which is a separate release decision.
