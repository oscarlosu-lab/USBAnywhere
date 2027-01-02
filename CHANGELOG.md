# CHANGELOG - USBAnywhere

## [Unreleased]

### Added
- **Privacy policy**: [PRIVACY.md](PRIVACY.md) explains what data the apps use, where it goes, how long it is kept and how to delete it. The README now says that automatic update checks are on by default in version 4.x.

### Fixed
- **Installer cleanup (Windows)**: removing leftovers of very old versions no longer relies on settings that any program of the user can change, so the installer cannot be led to delete a file from another folder.
- **Devices that did not come back after sleep (Windows)**: if the network was not ready yet when the PC woke up, the client gave up after one attempt. It now keeps trying, as it does after any other network cut.
- **Devices that waited for a key press after sleep (Windows)**: when the PC was woken by the network or a scheduled task, its devices did not come back until someone touched the keyboard or mouse. They now come back on their own.
- **Favorite options lost after sleep (Windows)**: a device restored at wake-up went back to the general latency mode and to following the device to another port. It now keeps the options it was connected with.
- **Linux `.deb` package**: its files now belong to the system (`root`) instead of the account that built the package.
- **Missing app icon (Linux)**: the packages did not include the icon that the menu entry asks for, so the menu showed a generic one or none.
- **Linux packages on a minimal system**: the `.deb` and Arch packages now ask for the libraries that the app needs (ICU, OpenSSL, fontconfig and X11). Without them it did not open. They also ask for Python, and the `.deb` for `usbip`, which are needed to connect devices.
- **Server address with a port (Linux)**: the window rejected addresses such as `192.0.2.10:13240`, which the rest of the app accepts.
- **Devices connected through a local tunnel (Windows and Linux)**: with addresses such as `127.0.0.1:13240`, the app and `usbanywhere-ctl` sent the list, share, stop sharing and usage messages to this computer instead of the remote server. The list could show devices from this computer, and disconnecting or going to sleep could stop sharing one of them.
- **Linux menu entry**: the menu entry and the administrator permission file in the Linux download had Windows line endings.
- **Taking a device back (Linux)**: when the owner stopped sharing a device that a client was using, that client reconnected and took it again at once. Now it stays away until the owner shares the device again or another client uses it.
- **Two clients and one device (Linux)**: a client could take or release a device that another client was using. The server now answers that it is in use, as the Windows server does. A device can still be taken over when its client stops contacting the server. The Linux client now contacts it every 10 seconds while a device is attached, and so does the next Android version; Android 4.0.1 and earlier are protected only for the first 30 seconds.

## [4.0.1] - 2027-01-01

### Added
- **Update notice**: the Windows and Linux clients show a banner when a new version is available, with a 24-hour snooze and a skip-version option. Downloads are checked against the published SHA-256 before use.
- **Move from SnakeUSBIP (Windows)**: the installer offers to uninstall SnakeUSBIP and keeps your favorites, settings, start-with-Windows choice and desktop shortcut. Silent installations never remove it.
- **Other USB sharing programs (Windows)**: the activity log tells you when VirtualHere, USB Network Gate, USB Redirector or FlexiHub is running. Nothing is closed or blocked.

### Fixed
- **Stream-only favorites reattached after the stream ended (`#49`)**: `ConnectionMonitorService` no longer reconnects `only-during-stream` favorites while no stream is active. Reconnection during a stream, `always` and `manual` favorites, and other devices with the same `VID:PID` are unchanged. Thanks to **[@MoisQT](https://github.com/MoisQT)** for the report, the proposed fix and the test cases.
- **Linux `usbanywhere-ctl` crash with attached devices**: `attach`, `detach` and `suspend` no longer fail when a device is already attached; the local vhci port and the remote TCP port are now kept separate.
- **Linux package**: the desktop app and `usbanywhere-ctl` can be run right after unpacking; before, they lacked the executable permission.
- **Linux suspend and resume**: devices attached through a TCP port other than 3240 are restored through that same port.
- **Empty box instead of the diagnostics icon**: the diagnostics and log export buttons on Windows now use an icon that Windows can draw.
- **Controllers lost in the middle of a stream (Windows)**: when a device comes back with another USB bus ID, for example after turning a controller off and on, the client finds it again and stops trying the old address. Thanks to **[@MoisQT](https://github.com/MoisQT)** for testing the beta on real hardware and reporting it.
- **Devices taken back by the server owner (Windows)**: when the owner disconnects a device from a 4.0.1 Windows server, the client tells you and stops reconnecting by itself.
- **Release requests without an answer (Windows)**: after you ask another user to release a device, the client now tells you if the request was accepted, declined or expired.
- **TLS connections and sleep (Windows)**: devices connected through TLS are no longer treated as lost, and after the PC wakes up `only-during-stream` favorites are restored only if a stream is active.
- **Clear answer when a USB device is in use (Windows)**: connecting to a device that a program holds open no longer waits for more than a minute; the client says it is in use, in your language.

### Notes
- **Unrecognized streaming programs**: `only-during-stream` recognizes Sunshine, Apollo, Vibepollo, Vibeshine, Parsec and Steam Remote Play. With any other program (for example, Virtual Desktop), choose `always`: without a recognized stream, `only-during-stream` favorites are no longer reconnected after a network drop.

## [4.0.0] - 2026-12-29

### Added & Changed
- **Unified Ecosystem Version (`v4.0.0`)**: Aligned `USBAnywhere` (Windows/Linux/macOS), `USBAnywhere-Server`, and `USBAnywhere-Android` on `v4.0.0`.
- **Mutual TLS 1.3 / 1.2 Secure Pairing (`#48`)**: Added per-server mTLS pairing over TCP `3243` with non-exportable Windows CNG ECDSA P-256 keys (Linux PKCS#8 `0600` keypair), Windows 10 `mTLS 1.2` fallback, strict leaf certificate/EKU/pin verification, TLS 1.3 post-handshake alert classification (`TrustFailure` vs `TransientNetwork`), immediate revocation/forget bridge teardown, and 15-language two-tab `PairServerDialog`.
- **100% Native C# Windows Client**: Removed third-party user-space CLI/MSI dependencies; `VhciNativeClient` and the native kernel driver installer now communicate directly over IOCTL with untouched Microsoft WHQL-signed UDE kernel drivers (`usbip2_ude` + `usbip2_filter`, x64/ARM64), with conditional `NeedsDriverUpdate` checks.
- **Obsidian UX, 15-Language Quick Switcher & Diagnostics**: Refreshed desktop UI styling with an instant `English ↔ System` language toggle across 15 locales and 1-click Zero-Leak diagnostic export.
- **Linux Gadget BusID Support (`usbip-vudc.<n>`)**: Extended `InputValidator.BusIdRegex` to accept Linux virtual UDC gadget BusIDs with 5 regression unit tests (`438/438` client unit tests).
- **Linux Uninstaller & Portability Fixes**: Updated `scripts/uninstall-server-linux.sh` for full artifact cleanup, normalized `docker/Dockerfile` to LF, and added explicit UTF-8 encoding in `scripts/tests/test_control_suite.py`.
- **Simplified Chinese (`zh-CN`) Localization Polish (`#35`)**: Refined terminology for *detach* (`断开`), *certificate pinning* (`证书锁定（Certificate Pinning）`), *rotate key* (`轮换`), *driver not instantiated* (`尚未创建设备实例`), and *in use by* (`正被 {0} 使用（{1}）`). Thanks to **[@chinalaunchkit](https://github.com/chinalaunchkit)** for the native review.
- **Community Credits**: Thanks to **[@Syntax-Read3r](https://github.com/Syntax-Read3r)** for inspiring the mutual TLS secure pairing workflow (`#48`), **[@DaydreamerPP](https://github.com/DaydreamerPP)** for inspiring the Android persistent USB `device_filter.xml` support (FTDI/Digilent, ASIX AX88179, Xilinx Platform Cable II), **[@drxenonbloom](https://github.com/drxenonbloom)** (`#44`, `#45`), and **[@zer0ish](https://github.com/zer0ish)** (`#41`).

## [3.8.0] - 2026-12-26

### Added & Fixed
- **Stale Server List & Live Status Fix (`#46`)**: Prevents disconnected or removed servers from remaining stuck as online in the client UI.
- **Linux USB Port & Enumeration Fix (`#47`)**: Hardened Linux server USB port discovery and export handling across hubs and re-enumerations, plus Avahi `platform=linux` TXT metadata.
- **Custom USB/IP TCP Port (`#45`)**: Fixed `VhciNativeClient` port propagation on attach/detach and added full custom TCP port support across the Windows client, Linux CLI (`usbanywhere-ctl policy port <port>`), and paired servers.
- **Multi-User & Shared Teams (`#44`)**: Added server-side device nicknames, strict Shared-Only mode, active occupant tracking with 15 s explicit `CLAIM` grace window, and the interactive `REQUEST_RELEASE` / `POLL_REQUESTS` / `RESPOND_RELEASE` / `RELEASE_STATUS` workflow localized across all 15 languages.
- **TLS Tunnel Hardening & Driver Status**: Enabled TCP `NoDelay`, keep-alive (`20/5/3`), `AllowRenegotiation = false`, and a 10 s TLS handshake timeout (`ConfigureTunnelSocket`), and surfaced `NO_INSTANCIADO` states cleanly as `StatusWarning`.
- **Synced Ecosystem Submodules**:
  - `server-windows` (`USBAnywhere-Server v3.7.0`): Custom TCP port (`#45`), multi-user teams (`#44`), macOS Swift per-endpoint URB quotas (`32`), decoupled bounded TCP reply writer (`256`, `5 s`), hardened `selectAlternateInterface`, interface-pause retry, benign HID stall handling, `HidIdleRateTracker`, Bonjour `audio=1`, and TLS hardening (`216/216` .NET tests + Swift `macos-15`).
  - `server-android` (`USBAnywhere-Android v3.6.2`): `EAGAIN` handling, `EndpointBackpressureTracker`, `ReplyWriteQueue` (`256`, `5 s`), 30 s async OUT timeout, `tcpNoDelay`/`keepAlive`, `ACTION_DISCONNECT_CLIENTS`, NSD TXT metadata (`proto`/`platform`/`audio=1`), and compact `ServerTab` status + Disconnect button in all 15 locales (`97/97` tests).

## [3.7.1] - 2026-12-24

### Added & Fixed
- **Protocol Framing & High-Speed `bInterval` Safety (`UsbipWireGuard`)**: Added zero-allocation payload/URB bounds checks and exponential High-Speed `bInterval` microframe helpers with unit tests (`UsbipWireGuardTests`).
- **Windows Tray Autostart & Notification Controls (`ClientStartupService`, `NotificationService`)**: Added system-tray toggles for **Start with Windows** and **Desktop notifications** localized across all 15 languages (`ClientStartupAndNotificationTests`).
- **Synced Ecosystem Submodules (`v3.6.1`)**:
  - `server-windows` (`USBAnywhere-Server v3.6.1`): Zero-alloc `UsbipWireGuard`, macOS Swift `.app` bundle with conditional Developer ID signing/notarization, LaunchAgent support, `FragmentedStreamBuffer`, `EINTR` retry, `EndpointPauseCoordinator` protecting `EP0`, HS HID `bInterval` fixes, and `CsWin32 0.3.382`.
  - `server-android` (`USBAnywhere-Android v3.6.1`): Fragmented TCP URB framing (`readFully`), strict `OP_REP_DEVLIST` bounds validation, HS `bInterval` clamping, and `androidx.core:core-ktx 1.20.0`.

## [3.7.0] - 2026-12-16

### Added & Fixed
- **Unified Linux Desktop GUI (`USBAnywhere.Linux`)**: Added Avalonia desktop application with Polkit elevation, system tray integration, and 15-language localization.
- **Linux `usbip-host` driver restore & stale session cleanup**: Automatically restores original USB drivers on unbind and cleans up stale USB/IP sessions.
- **Control plane hardening & tooling parity**: Added control rate-limiting, idle release, dual-ABI preparation, and `usbanywhere-ctl` parity.
- **Dependencies & unified release packaging**: Updated `Microsoft.Extensions.{DependencyInjection,Logging,Logging.Console}` to `10.0.16` (`#42`) and integrated `USBAnywhere-Linux-v3.7.0.tar.gz` into `Publish-Release.ps1`.

## [3.6.8] - 2026-12-15

### Added & Fixed
- **Interface in 15 languages**: English, Spanish, Simplified Chinese, Japanese, Korean, German, French, Portuguese, Hindi, Arabic (right-to-left), Russian, Italian, Indonesian, Turkish and Polish, detected from the system language, with a one-click English ↔ System toggle.
- **VID:PID favorites & automatic reconnect (`#41`)**: `FavoriteDevice.MatchByHardwareId` (enabled by default) automatically remaps changing remote BusIDs (e.g., Android `usbfs` re-enumeration or USB hub port shifts) by `VID:PID` in `ConnectionMonitorService` and manual favorite connects (`ConnectFavoriteAsync`), with a per-favorite **Match by VID:PID** context-menu toggle localized in all 15 languages (`331/331` client unit tests).
- **Better device names**: an extra USB ID database (`usb.ids.extra`) plus a fallback to the device's own descriptor strings when a `VID:PID` is unknown.
- **Right-to-left fixes**: bus IDs, device names and IPs keep their bracket order in Arabic; the scan log shows the number of servers found.
- **Hardening & packaging (`usbanywhere-ctl 3.6.8`)**: user-supplied hosts are sanitized before logging, test and tooling subprocess calls have timeouts, `SHA256SUMS.txt` uses normalized LF line endings, and README install links point to `/releases/latest` (`#34`).
- **Docs & ecosystem parity**: redesigned Hallmark landing and laser / 3D printer guide pages, hardware compatibility report form for issues, and synced `USBAnywhere-Server v3.5.8` (15 languages, `usb.ids.extra`, descriptor fallback) + `USBAnywhere-Android v3.5.5` (15 languages, `usb.ids.extra`, Android lint hardening).

## [3.6.7] - 2026-12-10

### Added & Fixed
- **Smarter CLI targets for Moonlight / Sunshine / Apollo (`CliTargetResolver`, `#10`)**: `--connect` / `--attach` now accept an IP, **hostname / mDNS** (`usbip-host.local`), saved server name or **MAC address** (resolved via the local ARP table), and a BusID **or `VID:PID`** (`045e:02fe`), resolving the active remote BusID automatically. `--disconnect-all` detaches everything for clean stream *Undo* commands.
- **Right-click disconnect fix (`ConnectedDeviceMatcher`)**: The main device list now matches attached ports reliably when disconnecting from the context menu.
- **USB ID database refresh (`usb.ids` 2026.11.25)**: Updated vendor/product names (new SDRplay RSP1B / nRSP-ST / RSPdxR2, Casio fx-CG50, Dell Control Vault fingerprint reader and more).
- **Linux server maintenance (`usbanywhere-ctl update`)**: New one-command updater; the installer no longer performs Arch/Manjaro partial upgrades (`pacman -Syu`), the systemd unit recovers cleanly on restart, and Steam Controller / Valve dongles (`28de`) are reset from `hid-steam` before binding.
- **Laser engraver & 3D printer guide**: New LightBurn / GRBL / OctoPrint walkthrough (`docs/laser-3d-printing.html`, EN/ES) plus Scoop and AUR packaging manifests.
- **Ecosystem parity**: Synced `USBAnywhere-Server v3.5.7` (macOS `IOUSBHost` hardening) and `USBAnywhere-Android v3.5.4` (HID/UVC diagnostics, TCP keepAlive).

## [3.6.6] - 2026-12-08

### Added & Fixed
- **Windows 11 24H2/25H2 Driver Safety Advisory (`DriverService`, `DriverSafetyAdvisoryTests`)**: Added `EvaluateDriverSafetyAdvisory` to detect Windows 11 25H2+ (`26200+`) and legacy `usbip2_ude.inf` dates before `09/22/2026` (mitigating `PFN_LIST_CORRUPT` `0x4E`).
- **Portable Thread Pool & Custom GameStream Base Port**: Added portable thread pool bounds and configurable GameStream base port support.
- **Synced Windows/macOS Server (`v3.5.6`) & Android (`v3.5.3`)**:
  - Updated `server-windows` submodule to `v3.5.6` (`IOUSBHost` `kIOReturnUnderrun` short-packet fix on macOS + `VBoxUSB.inf` 7.2.x advisory on Windows).
  - Updated `server-android` submodule to `v3.5.3` (hardened native `usbfs` `EOVERFLOW`/`EACCES`/`EPERM` handling, `isFatalDeviceGoneError`, and OLED Keep-Awake dim mode).

## [3.6.5] - 2026-12-08

### Added & Fixed
- **1-Click Detailed Diagnostic Log Export (`KernelDiagnosticsService`, `MainWindow`)**:
  - Added a visible **`🩺 Export Log`** button in the Activity Log header (alongside `Clear`) that opens a `SaveFileDialog` (Desktop by default), reveals the generated `.zip` in File Explorer (`/select`), and offers a 1-click prompt to open GitHub Issues.
  - Fixed portable-mode log collection by injecting `IEnvironmentService` (`_env.LogsPath`) and reading active/locked `.log` files safely via `FileShare.ReadWrite`.
  - Added `--export-diagnostics [path] [--json]` headless CLI flag (`App.xaml.cs`).
- **Linux/macOS CLI (`usbanywhere-ctl v3.6.5`)**:
  - Added `usbanywhere-ctl export-logs [-o path] [--json]` and interactive dashboard option `[e] Export Diagnostic ZIP` with bounded captures and redacted `control_token`.
- **Synced Windows/macOS Server (`v3.5.5`) & Android (`v3.5.2`)**:
  - Updated `server-windows` submodule to `v3.5.5` (matching 1-click diagnostic export across Windows, macOS, and Android) and linked `USBAnywhere-Android v3.5.2` (rootless native `usbfs` Isochronous + `CLEAR_HALT` engine, hub filtering, and remembered USB devices).

## [3.6.4] - 2026-12-04

### Added & Fixed
- **Active Stream Detection (`#30`) & Dynamic Context Menu (`#31`)**:
  - Verified active Sunshine/Vibepollo/Apollo/Vibeshine streams via dual-stack UDP listeners (`47998–48000`) and gated context menu items cleanly by selection type (`ContextMenuVisibilityResolver`).
  - Added Valve (`28de`) and Pimax (`34a4`) low-latency guards and synced Windows/macOS Server `v3.5.4` (`IOUSBHost` transport hardening).

## [3.6.3] - 2026-12-03

### Added & Fixed
- **Automatic Logitech Unifying DJ-to-HID Fix (`LogitechUnifyingQuirk`, `UsbipService`, `MainWindow`)**:
  - Automatically switches virtualized Logitech Unifying receivers (`046d:c52b`, `046d:c532`) from Linux `hid-logitech-dj` mode back to standard Windows HID mode right after attach and on kernel-persistent reconnects (resolving Logitech K400 / K400 Plus keyboard/touchpad input not working after attaching from Raspberry Pi / Linux).
  - Strictly filters via the PnP parent chain (`CM_Get_Parent`) to USB/IP VHCI-attached receivers (`usbip2_ude` / `usbip_vhci`), leaving any local physical Unifying dongle untouched.
  - Verifies the `MI_02` collection supporting Output Report ID `0x20` and sends `20 FF 80 00 ...` padded to `OutputReportByteLength` via `HidD_SetOutputReport` (with brief PnP enumeration retries and per-path debouncing).
- **Synced Windows Server `v3.5.3`**: Includes strict portable `usbipd-win` `Devices` registry detection, Windows Game Controller OEM name resolution, and SimRacing/Flight-Sim icons.
- **Verification**: `188/188` Client xUnit tests passing (`LogitechUnifyingQuirkTests` added).
- **Community Credits**:
  - Thanks to the **[r/UsbAnywhere community post ("Fix for Logitech K400 connecting but not working")](https://www.reddit.com/r/UsbAnywhere/comments/1y9ctvj/fix_for_logitech_k400_connecting_but_not_working/)** for diagnosing the Linux `hid-logitech-dj` state persistence and sharing the HID output report fix.
  - Thanks to **[@drowhunter](https://github.com/drowhunter)** for the Windows Server `v3.5.3` Game Controller OEM name and portable driver detection improvements.

## [3.6.2] - 2026-12-02

### Fixed
- **English Translations & Bilingual Installer (`#27`)**: Removed duplicate `btn_pair` dictionary entry overriding English text, localized `PairServerDialog` and runtime pairing/API-token/attach-mode log messages, and localized Inno Setup tasks and uninstall shortcuts via `[CustomMessages]`.
- **CIDR-Aware Subnet Discovery (`#28`)**: Replaced hardcoded `/24` assumption with actual interface `IPv4Mask` detection (`NetworkScanner.BuildCidrFromInterface`), real subnet broadcast UDP `3241` probing, bounded TCP scan concurrency (`96`), and a `4094`-host window centered on the local IP for large subnets.

### Added
- **Dynamic Window Title Version**: Displays the current application version in the Windows Client window title (`1fccc78`).

## [3.6.1] - 2026-11-28

### Fixed
- **Windows Client `MainWindow` Layout & ES/EN Localization (`MainWindow.xaml`, `MainWindow.xaml.cs`, `LocalizationService.cs`)**:
  - Expanded window dimensions to `780x820` (`MinWidth=760`, `MinHeight=780`), converted the title bar to a 3-column responsive grid, widened the server IP box/toolbar buttons, and separated bottom status-bar checkboxes (`chkSessionIsolation` on its own row) from `btnReceiveMode` / driver buttons to eliminate overlapping controls.
  - Added full ES/EN localization for `btnPair`, `chkLocalApi`, `btnCopyApiToken`, `chkSessionIsolation`, and the `menuAttachMode` context submenu.
- **GitHub Pages & Documentation Parity (`docs/index.html`, `docs/*.md`, `SECURITY*.md`)**:
  - Updated `docs/index.html` Server/Android/macOS download links to `v3.5.0`, refreshed `capture_01_mainwindow_dark.png`, and updated all user/security manuals for `v3.6.0`/`v3.6.1`.

## [3.6.0] - 2026-11-27

### Added
- **Zero-Config 6-Digit / `UA2:` Pairing & Pinned TLS 1.3 Tunneling (`PairServerDialog`, `PairingClientService`, `TlsTunnelBridge`)**:
  - Added one-click pairing (`--pair <host> <code>` CLI + `PairServerDialog` GUI with `UA2:` QR/token auto-fill) and automatic loopback TLS 1.2/1.3 bridging with constant-time SHA-256 certificate pinning in `UsbipService`.
- **Multi-Provider Streaming Handoff & Per-Device Modes (`StreamingSessionMonitor`, `MainWindow`)**:
  - Detects **Sunshine, Apollo, Vibeshine, Vibepollo, Parsec, and Steam Remote Play** and auto-attaches/detaches favorites configured with `AttachMode = "only-during-stream"` (configurable from the device context menu).
- **Windows Multi-Session Isolation (`SessionIsolationService`)**:
  - Enforces WTS session ownership for attached ports and prevents disconnected/inactive sessions from triggering background auto-connects.
- **Local HTTP REST Control API, MCP Server & Home Assistant Guide (`LocalControlApiService`, `usbanywhere-mcp.py`, `docs/HOME_ASSISTANT.md`)**:
  - Added loopback HTTP/JSON API (`127.0.0.1:13241`) with Bearer token auth, pure-stdlib JSON-RPC 2.0 MCP server (6 tools), and headless `--status` / `--doctor` CLI flags.
- **Smart Favorites `[Rev:XXXX]` Disambiguation, Driver `0.9.8.2` Dual-ABI & Linux Hardening**:
  - Added hardware revision disambiguation for dual identical `VID:PID` dongles, dual hyphenated/underscore persistence formatting (`recv_mode=low-latency|zero-copy`), automatic Linux USB autosuspend disablement, pre-bind `--reset`, systemd `usbipd` `bind_address` drop-ins, and updated 8-frame square high-DPI icons (`16..256 px`).

### Fixed
- **Pre-Release E2E & Stress Hardening (`App.xaml.cs`, `LocalControlApiService`, `UsbipService`, `PairingClientService`, `TlsTunnelBridge`, `usbanywhere-ctl`, `usbanywhere-mcp.py`, `USBAnywhere.iss`)**:
  - Enabled non-elevated headless `--status --json` / `--doctor --json` execution with pure JSON output (suppressing console logger noise).
  - Added `SemaphoreSlim` concurrency bounds, 5s/10s socket & TLS handshake timeouts, HTTP `400` on malformed JSON, `TOKEN` control header propagation, and bounded `ST_NODEV` attach retries.
  - Restricted remote `PAIR_CREATE` on Linux TCP `3241` to loopback unless `control_token` is set, persisted pairing state (`0o600`), raised `listen(64)`, added non-blocking `logs` defaults, and isolated MCP `stdout` from `usbanywhere-ctl` prints.
  - Assigned an independent `AppId` in `USBAnywhere.iss` with safe legacy uninstall key cleanup that preserves user data, VHCI drivers, and coexisting `SnakeUSBIP` installations.

## [3.5.0] - 2026-11-26

### Added
- **Windows Kernel Boot Persistence & Custom USB Serials (`VhciNativeClient.cs`, `KernelConfigService.cs`)**:
  - Added native VHCI IOCTL support for kernel-level persistent device attachments across reboots (`SetKernelPersistentDevicesAsync`, `GetKernelPersistentDevicesAsync`), custom per-device USB serial strings, and configurable Virtual Hub USB 2.0 / USB 3.0 port counts.
- **One-Click Diagnostics Bundle Export (`KernelDiagnosticsService.cs`)**:
  - Exports a ZIP diagnostics archive containing driver state, imported VHCI ports, Virtual Hub configuration, and recent logs directly from the UI.
- **Linux `usbanywhere-ctl` Control API Hardening & UAS Detection**:
  - Added optional IP allowlist (`allowed_ips`) and constant-time HMAC `control_token` authentication (`policy allow-ip|deny-ip|set-token|clear-token`) for TCP `3241`, plus UAS (`usb-storage` / `uas`) storage device detection warnings.
- **Linux `usbanywhere-ctl` Interactive `sudo`, Dashboard Modes & Client Sleep Guard (PR #21 by @50P15)**:
  - Preserves TTY/non-interactive `sudo` re-exec properly, expands server/client dashboard modes, adds an optional `client-guard` sleep inhibitor service (`systemd-inhibit`), and adds 35 native Linux unit tests (`scripts/tests/test_control_suite.py`).

### Fixed
- **Wi-Fi Dynamic Bind Resilience & `0xE102xxxx` VHCI Error Mapping (`UsbipService.cs`, `VhciNativeClient.cs`)**:
  - Increased TCP `3241` dynamic `BIND`/`UNBIND` timeouts and added retry recovery on transient `ST_NA` / `ST_DEV_BUSY` / `ST_NODEV` attach responses (`0xE101xxxx` and `0xE102xxxx`), plus human-readable error mapping.
- **CLI Custom Serial Parity & ES/EN Menu Localization (`MainWindow.xaml.cs`)**:
  - Forwarded saved custom USB serials in `--connect` / `--attach` IPC calls and localized all kernel persistence, hub port, serial, and diagnostics log/status messages.

## [3.4.1] - 2026-11-20

### Added
- **Single-Instance IPC Forwarding (`--connect` / `--attach`)**: Launching `USBAnywhere.exe --connect` or `--attach` forwards the attach request directly to the active instance via named IPC pipe instead of opening duplicate windows.

### Fixed
- **CI, CodeQL & OpenSSF Scorecard Hardening**: Fixed C# CodeQL analysis targeting, pinned GitHub Actions by full commit SHA, and scoped workflow token permissions.

## [3.4.0] - 2026-11-15

### Added
- **Direct Native Windows VHCI IOCTL Client & Push Events (`VhciNativeClient.cs`)**:
  - Eliminated repeated `usbip.exe` subprocess spawning, stdout regex parsing, and per-call directory SHA-256 hashing on Windows by communicating directly with `usbip2_ude` (`GUID_DEVINTERFACE_USBIP_VHCI`) via P/Invoke `DeviceIoControl` (`GET_IMPORTED_DEVICES`, `PLUGIN_HARDWARE`, `PLUGIN_HARDWARE_ONCE`, `PLUGOUT_HARDWARE`, `STOP_ATTACH_ATTEMPTS`) with automatic multi-revision VHCI ABI compatibility and clean `usbip.exe` fallback when the kernel interface is absent.
  - Added asynchronous overlapped `ReadFile` / `CancelIoEx` push event monitoring (`RunDeviceStateListenerAsync`) to update connected device trees immediately on plug/unplug transitions.
- **Linux `usbip-host` Control IN `URB_SHORT_NOT_OK` Kernel Patch**:
  - Added `patches/rpi-dwc-usbip-host/04-clear-short-not-ok.patch` restricting `URB_SHORT_NOT_OK` in `masking_bogus_flags()` to Bulk and Interrupt IN endpoints so Control IN variable-length transfers (HID feature reports, FIDO/security keys) do not fail with `-EREMOTEIO`.

### Fixed
- **Windows 11 Multi-Size Tray Icon Sizing**:
  - Updated `MainWindow.InitializeTrayIcon()` to load tray icons using `Forms.SystemInformation.SmallIconSize` instead of a hardcoded `32x32` size, preventing blank or clipped notification area icons on high-DPI Windows 11 builds.

## [3.3.1] - 2026-11-11

### Fixed
- **Client Instant TCP `UNBIND` & Replug Backoff (Issue #9)**:
  - `UsbipService.DetachDeviceAsync` now dispatches an asynchronous fire-and-forget `UNBIND <busid>` to TCP `3241` alongside `usbipw detach` so Linux servers release shared devices immediately instead of waiting for the kernel status transition.
  - `ConnectionMonitorService` tracks progressive reconnect delays (`3s`, `6s`, `12s`, capped at `30s`) while `BindRemoteDeviceAsync` retries cleanly during slow USB re-enumeration.
- **Linux Server `usbanywhere-ctl` & Raspberry Pi `dwc_otg` Kernel Patch Bundle (Issue #9)**:
  - Synced `scripts/usbanywhere-ctl` (per-`busid` locks, `udevadm settle`, real `usbip_status` verification, and automatic `SDEV_ST_ERROR` recovery) and bundled `patches/rpi-dwc-usbip-host/` into `USBAnywhere-Linux-v3.3.1.tar.gz` (with the corrected `usbip-host-y := stub_dev.o stub_main.o stub_rx.o stub_tx.o` Kbuild fix).

## [3.3.0] - 2026-11-10

### Added
- **Universal Linux Client Mode (`usbanywhere-ctl` v3.3.0)**:
  - Full client support on Linux (Ubuntu, Debian, Mint, Arch, Fedora, SteamOS, Bazzite) via the kernel `vhci_hcd` virtual host controller.
  - Seamless compatibility with **On-Demand Dynamic Binding (`TCP 3241`)**: `usbanywhere-ctl` automatically queries `LIST` on TCP 3241, dispatches `BIND <busid>` prior to `usbip attach`, and sends `UNBIND <busid>` on `disconnect` to return the peripheral to the remote host.
  - New CLI commands (`scan [subnet]`, `remote <ip>`, `connect <ip> <busid>`, `disconnect [port|all]`, `ports`) and interactive Control Dashboard options (`[9]` Connect Remote Device, `[0]` Disconnect Client Port).

### Fixed
- **DualSense Audio Interface De-Authorization & Raspberry Pi `dwc_otg` Diagnostics (Issue #6)**:
  - Updated `99-usbanywhere-dualsense-fix.rules` to match `ENV{DEVTYPE}=="usb_interface"` using parent `ATTRS{idVendor}=="054c"` and `ATTR{bInterfaceClass}=="01", ATTR{authorized}="0"` for both `0ce6` (DualSense) and `0df2` (DualSense Edge), plus automatic `dwc_otg` warning in `usbanywhere-ctl doctor`.
- **Unix LF Line-Ending Enforcement**:
  - Enforced `eol=lf` via `.gitattributes` across all shell scripts (`*.sh`), `udev` rules (`*.rules`), and `usbanywhere-ctl`.

---

## [3.2.0] - 2026-11-01

### Added
- **Obsidian Precision Design System (v3.2.0)**:
  - Complete visual overhaul across `MainWindow`, `SshDialog`, and `VpnDialog` featuring high-contrast dark obsidian surfaces (`#0B0C0E` / `#121418`), electric lime primary actions (`#D2F800` with `#0B0C0E` text), and dynamic theme switching (`DynamicResource` tokens for Dark and Light modes).
- **On-Demand Dynamic Control API & Zero-Config Discovery (TCP/UDP 3241)**:
  - Full client support for querying remote servers running in On-Demand mode (0 pre-exported devices on TCP 3240) via TCP 3241 `LIST`.
  - Synchronous response validation for TCP 3241 `BIND <busid>` (`OK` vs `DENIED` host policy feedback) with automatic post-bind stabilization retry on `usbip attach`.
  - Parallel UDP 3241 broadcast discovery (`USBANYWHERE_DISCOVERY_PROBE`) alongside TCP 3240 and TCP 3241 scanning in `NetworkScanner`.
- **Host Export Policy & Composite Interface Protection (`usbanywhere-ctl` v3.2.0)**:
  - Added `/etc/usbanywhere/policy.json` and `usbanywhere-ctl policy` CLI (`mode`, `allow`, `deny`, `protect-hid`, `protect-storage`, `reset`) across Linux and macOS servers.
  - Added child interface class inspection (`bInterfaceClass` for composite USB devices `0x00`/`0xef`/`0xff`), Valve Steam Controller (`28de:*`) recognition, and USB Hub (`0x09` / `1d6b:*`) exclusion.

### Fixed
- **Fixed On-Demand Dynamic Inventory Early Return**:
  - Removed premature return in `UsbipService.ListRemoteDevicesAsync` when `usbip.exe -l` returned empty stdout, allowing `TryQueryDynamicInventoryAsync` (TCP 3241) to enumerate physical devices on On-Demand servers.
- **Fixed Theme Startup Override & Button Contrast**:
  - Updated `MainWindow.ApplyTheme` to use Obsidian Precision v3.2.0 palettes instead of legacy colors, fixing unreadable text contrast on `Scan` and primary action buttons in both Dark and Light themes.
- **FixedCRLF Line Endings & Legacy Autobind Service on Linux**:
  - Enforced `eol=lf` via `.gitattributes` and added defense-in-depth CRLF stripping in `SshProvisioningService` before executing `/tmp/usbanywhere-install.sh`.
  - Updated Linux installer to stop and purge legacy `usbanywhere-autobind.service` units so `usbanywhere-autounbind.service` never re-binds released devices.
- **Fixed Auto-Reconnect Race on Manual Disconnect**:
  - Unregistered devices from `ConnectionMonitorService` prior to invoking `DisconnectAsync` to prevent background reconnect timers from firing during manual detachment.

---

## [3.1.0] - 2026-10-31

### Added
- **Start Minimized to System Tray (Issue #2)**:
  - Added unattended background startup support via `--minimized` (`-m`) CLI switch.
  - New `StartMinimized` option in configuration, interactive checkbox in the Status UI panel, and quick toggle directly in the System Tray context menu.
  - Seamless background auto-connection of favorite devices on system boot without stealing window focus.
- **Dynamic Multi-Tenant Engine & On-Demand Binding (TCP 3241)**:
  - Integrated dynamic device inventory discovery and on-demand `BIND` dispatch before `usbip attach` in `UsbipService.cs`.
  - Enables full visibility of physical USB devices on Linux hosts even when unbound from the kernel driver.
- **VR & High-Bandwidth Device Optimization Guides**:
  - Comprehensive hardware and streaming configuration documentation (`VR_FACIAL_TRACKER_GUIDE_ES.md` and `VR_FACIAL_TRACKER_GUIDE_EN.md`) covering HTC Vive Facial Tracker, Meta Quest, VRChat / VRCFaceTracking, zero-copy buffer sizing, and dedicated Wi-Fi 6E/LAN topologies.
- **Linux Server Improvements (`usbanywhere-ctl`)**:
  - Built-in sysfs status watcher automatically unbinding peripherals back to the local host when the remote client disconnects (fixes Steam Controller Lizard Mode and input hijacking).
  - New `dynamic-daemon` running on TCP 3241 for on-demand listing and binding.
  - Dedicated `usbanywhere-autounbind.service` systemd service unit.

---

## [3.0.1] - 2026-10-26

### Security & Hardening (Zero-Trust Audit)
- **Binary & DLL Integrity Gate (Findings C-01, F-04, A-02)**:
  - Synchronized and cryptographically verified SHA-256 hashes in `UsbipService` and `UsbipBinaryIntegrityTests` for `usbipw.exe`, `devnode.exe`, companion DLLs (`libusbip.dll`, `resources.dll`), and drivers across x64 and ARM64.
  - Implemented fail-closed execution gate blocking tampered or unverified native binaries and companion DLLs before launching sub-processes.
  - Mitigated binary planting vectors (F-01, F-05) by binding `pnputil.exe`, `cmd.exe`, and `wt.exe` strictly to absolute System32 and WindowsApps paths.
- **Linux & Container Security Hardening (Findings C-01, A-03, M-01, M-03)**:
  - Hardened `scripts/install-server.sh` with strict bash modes (`set -euo pipefail`), `curl -fsSL`, and a safe auto-export policy excluding local HID (Class 03: keyboards/mice) and Mass Storage (Class 08: USB disks) by default via `/etc/default/usbanywhere`.
  - Added root `.dockerignore` excluding 1.9 GB build caches, Git history, and `.env*` secrets from Docker daemon context.
  - Fixed Dockerfile context to copy `scripts/install-server.sh` and added `docker/entrypoint.sh` enforcing the safe class policy in containers.
- **Server Windows Hardening (Findings SW-01, SW-02)**:
  - Restricted Windows Firewall rules for TCP port 3240 to `profile=private,domain` and `remoteip=localsubnet` or explicit subnet whitelists.
  - Removed unused PIN configuration placeholder and bumped `Microsoft.NET.Test.Sdk` 17.12.0 for .NET 9 alignment.

### Fixed & Improved
- **Process & Lifecycle Robustness (Findings F-13, F-14, H-11, C-03)**:
  - Added recursive process tree termination (`Kill(entireProcessTree: true)`) on timeouts to eliminate orphaned USB/IP child handles.
  - Implemented non-blocking asynchronous driver status queries in `DriverService` eliminating UI startup freezes.
  - Exact `(ServerIP, BusId)` matching during device disconnect to prevent ambiguous port detachments across identical IP subnets.
  - Asynchronous graceful shutdown hooked into `OnClosing` and update flows, ensuring all active remote ports are cleanly detached.
- **UX & Observability Enhancements (Findings F-11, H-06, H-07, H-14)**:
  - Added Enter key shortcut on Server IP input field to trigger immediate server device enumeration.
  - Integrated `FileLoggerProvider` connecting standard `ILogger` to rolling daily disk logs in `%LOCALAPPDATA%\USBAnywhere\logs`.
  - Global unhandled exception handlers catching UI dispatcher, AppDomain, and unobserved task exceptions.
  - Explicit error reporting when checking for updates instead of ambiguous "You have the latest version".
- **Documentation & Packaging Parity (Findings F-18, B-06, M-09, M-10, M-11, C-02)**:
  - Added `README_ARM64.md` documenting Test Signing (`bcdedit /set testsigning on`) requirements on Windows ARM64.
  - Fixed 404 links and unified service names across English and Spanish documentation.
  - Updated Scoop and WinGet manifests with v3.0.1 release URLs and SHA-256 hashes.
  - Unified solution-wide versioning via `Directory.Build.props` (v3.0.1).

## [3.0.0] - 2026-10-24

### Added
- **Major Brand Evolution: USBAnywhere v3.0.0** 🌐
  - Rebranded from `SnakeUSBIP` to **`USBAnywhere`** — the free, open-source alternative to VirtualHere, VirtualUSB, and USB Network Gate.
  - Updated executable (`USBAnywhere.exe`), installer (`USBAnywhere_Setup_v3.0.0.exe`), portable packages (`x64` & `arm64`), UI header, system tray, and logs (`usbanywhere_YYYYMMDD.log`).
  - Automatic configuration migration from `%AppData%\SnakeUSBIP\config.json` to `%AppData%\USBAnywhere\config.json` on first startup.
- **1-Click Linux & Raspberry Pi Plug & Play Server Auto-Setup** ⚡
  - Added `⚡ 1-Click Auto-Setup` inside the SSH dialog and `scripts/install-server.sh` (`curl -sSL ... | sudo bash`) to automatically install `usbipd`, enable `usbip_core`/`usbip_host` kernel modules across reboots, configure `usbanywhere.service` (`systemd`), and install a `udev` hotplug rule (`99-usbanywhere-autobind.rules`) that auto-exports any plugged-in USB device.
- **Interactive Receive Mode Selector in Status Bar** 🏎️
  - Added live status bar toggle button (`⚡ Mode: Zero-Copy` / `🏎️ Mode: Low-Latency`) to switch kernel WSK receive modes on the fly and persist the preference in `config.json`.
- **Live Server Latency Meter (`[ms]`) & Custom Device Renaming (`✏️`)** 📊
  - Displays real-time TCP latency in milliseconds next to every discovered server in the `USB Hubs` tree.
  - Added `✏️ Rename` in the device context menu to assign custom friendly names per `VID:PID`.
- **Moonlight / Sunshine CLI Automation & Docker Server Support** 🎮
  - Added CLI flags `--minimized --connect <IP> <BUSID>` for seamless game-streaming automation.
  - Added `docker/docker-compose.yml` for deploying a Plug & Play USB/IP server on HomeLab/NAS systems (Proxmox, Unraid, TrueNAS, Synology).
- **Live VPN Peer Discovery (`Tailscale`, `ZeroTier`, `WireGuard`)** 🛡️
  - `VpnDialog` now performs live peer discovery and asynchronous TCP port `3240` probing (`1000 ms` timeout), importing selected peers directly into the main server tree.
- **Full HD 1080p Bilingual Video Tutorials (YouTube Edition)** 🎬
  - Included native 1080p MP4 video tutorials (`docs/youtube_tutorial_es.mp4` & `docs/youtube_tutorial_en.mp4`) with real WPF UI captures, neural voiceover, and `.srt` subtitles.
- **Expanded Zero-Trust Unit Test Suite (67 Tests)** 🧪
  - Expanded xUnit test suite to **67 passing tests** covering `UsbIdsService` hex normalization, custom device names, `LocalizationService` ES/EN parity, `InputValidator`, and atomic `ConfigService` persistence.

### Fixed & Hardened
- **Hardened Inno Setup Installer & Uninstaller (`USBAnywhere.iss`)** 📦
  - Added `AppMutex=USBAnywhere_SingleInstance_Mutex`, `CloseApplications=yes`, `UninstallDisplayIcon`, `--minimized` Windows startup argument, pre-install UDE node cleanup to prevent duplicate host controllers, synchronous `waituntilterminated` UDE cleanup on uninstall, and `[UninstallDelete]` cleanup of runtime directories (`logs`, `temp`, `data`).
- **Safe PnP Driver Lifecycle (`DriverService` & `CleanDrivers.ps1`)** 🛡️
  - Automatic detachment of active USB/IP devices prior to driver uninstallation.
  - Safe two-stage PnP driver removal (`/uninstall` followed by DriverStore `/force` fallback) that preserves physical USB 3.0 Root Hubs (`USB\ROOT_HUB30`) and third-party virtual USB adapters (e.g., `Parsec Virtual USB Adapter`).
  - Parallel `stdout`/`stderr` reading with 60-second process timeout in `DriverService.RunProcessAsync`.
- **USB Vendor/Product Hex Normalization (`UsbIdsService`)** 🔍
  - Fixed bug where `TrimStart('0', 'x')` stripped leading zeros from 4-digit hex VID/PIDs (`046d` Logitech, `0bda` Realtek, `045e` Microsoft, `05ac` Apple), and added automatic loading of the bundled 25,000+ entry `usb.ids` database.
- **Cryptographic Auto-Updater (`UpdateService`)** 🔄
  - Fixed `MainWindow` passing `updateInfo.HashUrl` (`SHA256SUMS.txt`) into `StartUpdateAsync` so mandatory SHA-256 verification succeeds.
- **Multi-Device Disconnect & Auto-Reconnect (`MainWindow` & `ConnectionMonitorService`)** 🔌
  - Fixed `DisconnectDeviceCoreAsync` matching `(ServerIP, BusId)` before `ServerIP` when multiple devices are attached from the same server.
  - Fixed `ConnectionMonitorService` executing all 3 reconnect attempts and firing `ConnectionRestored`.
  - Fixed `App.xaml.cs` tracking `_ownsMutex` before releasing the single-instance mutex on exit, and converted theme brushes to `DynamicResource` for live Dark/Light switching.

## [2.0.4] - 2026-10-19

### Added
- **Receive Mode Selection** ⚡
  - Added support for `--receive-mode=zero-copy` (high-throughput storage/webcams) and `--receive-mode=low-latency` (fast WSK event callbacks for HID devices like mice/keyboards).
  - Configurable via `DefaultReceiveMode` and per-favorite device settings.
- **Graceful Detach on Exit** 🔌
  - Application automatically releases all connected remote USB ports upon closing or system shutdown (`AutoDetachOnExit`), preventing the Linux server bus from remaining in a locked/busy state.
- **UDE Virtual Node Creator Integration** 🛠️
  - Integrated `devnode.exe` with SHA-256 integrity validation (`5B9C...6806`) for instantiating the `ROOT\USBIP_WIN2\UDE` virtual host controller in Windows PnP.
- **Active Device Detection** 🔍
  - Real-time PnP device queries via `pnputil /enum-devices /class USB` verifying active controller state rather than just staged DriverStore packages.
- **Unit Test Suite** 🧪
  - Added unit test coverage for `ConfigService` (atomic saving, corruption recovery, settings persistence). 49/49 tests passing.

### Fixed
- **Visual Driver Status False Positive** 🐛
  - Fixed bug in `MainWindow.xaml.cs` where missing drivers returning `"FALTANTE"` evaluated to true and displayed "Installed ✓". Now strictly checks for `"INSTALADO"`.
- **Connection Monitor Timer Re-entrancy** ⏱️
  - Fixed race conditions in `ConnectionMonitorService` by disabling `AutoReset` and ensuring sequential ticks with thread synchronization.
- **Atomic Configuration Persistence** 💾
  - Replaced direct file write with atomic `.tmp` + `File.Move(..., overwrite: true)` and file-level lock, eliminating 0-byte config corruptions on sudden exit.
- **Legacy Driver Conflicts** 🛡️
  - Completely removed obsolete 2022 `usbip_vhci` driver files to prevent dual-controller conflicts and ensure 100% compatibility with Windows 11 Core Isolation / Memory Integrity.
- **Uninstaller Device Node Cleanup** 🧹
  - Inno Setup uninstaller now removes the `ROOT\USBIP_WIN2\UDE` device node cleanly on uninstallation.

## [2.0.3] - 2025-12-27

### Added
- **Single Instance** 🔒 - Mutex prevents multiple app instances from running
- **Full Translation** 🌐 - Activity Log messages now translate when switching language

### Fixed
- **Tray Icon Cleanup** 🧹 - Fixed ghost tray icon when closing application
- **OnClosing Handler** - Proper disposal of NotifyIcon and ConnectionMonitor

### Added - USBAnywhere Server (Windows) 🖥️
- **New Component:** USBAnywhere Server - GUI wrapper for usbipd-win
  - Auto-installation of usbipd-win driver (bundled MSI)
  - One-click Share/Stop buttons for USB devices
  - Admin manifest (single UAC prompt at startup)
  - WMI-enriched device names (shows "CruzerBlade" instead of generic)
  - Uninstall option to clean up drivers

### Improved
- **Client Device Names** 📛
  - Now uses `usb.ids` database for descriptive remote device names
  - Shows "SanDisk Corp. : CruzerBlade" instead of generic text

## [2.0.2] - 2025-12-26

### Fixed
- **Auto-Update** 🐛
  - Fixed a critical bug where the application failed to parse release tags from GitHub API due to case sensitivity.
  - Added proper JSON property mapping for reliability.

## [2.0.1] - 2025-12-26

### Improved
- **Notifications** 🔔
  - Implemented hybrid notification system:
    - **Visible Window:** Custom WPF Toast popup (non-intrusive, auto-hides).
    - **Minimized:** Standard Windows BalloonTip (ensures visibility).
  - Notifications no longer accumulate in Windows Action Center.
- **Device Persistence** 💾
  - Application now detects devices that were already connected before startup.
  - Connected devices are prominently displayed with full descriptions.
- **Connection Monitor** ⚡
  - Reduced monitoring interval from 10s to 2s for faster disconnect detection.
  - Improved device matching logic (OR -> AND condition) to avoid false positives.
- **UI UX** ✨
  - Connected devices node now shows full device name and ID (e.g., `1-1: Camera (046d:0825)`).

## [2.0.0] - 2025-12-25

### Added
- **Revamped Architecture (Migration)** 🏗️
  - Complete codebase migration from PowerShell to **.NET 9 (C# / WPF)**.
  - Delivers higher performance, stability, and an ultra-fast native GUI.
- **Rename USB Devices** ✏️
  - New "Rename" context menu in the device list.
  - Allows assigning friendly names (e.g., "Laser Camera") that are persistently saved.
  - Your custom names take precedence over automatic hardware detection.
- **Updated Hardware Database** 📚
  - Updated `usb.ids` to the December 2025 version.
  - Native recognition of +17,000 new devices.
- **Complete x64 Distribution** 📦
  - Available as both **Portable** (ZIP) and **Installer** (EXE).

### Fixed
- **Identification:** Fixed hardware ID conflict for `0bda:5100` (Acmer Camera vs Realtek Adapter).
- **Logging:** Cleanup of redundant activity log messages.
- **Installer:** Fixed installer compilation errors.
