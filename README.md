# 🌐 USBAnywhere — The Free, Open-Source VirtualHere Alternative for Windows

🌐 **Language / Idioma:** **English** | [Español](README_ES.md)

**v4.0.0** | [🌍 Official Website](https://oscarlosu-lab.github.io/USBAnywhere/) | [📦 Releases & Downloads](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest) | [🌐 USBAnywhere Server (Windows & macOS)](https://github.com/oscarlosu-lab/USBAnywhere-Server) | [📱 USBAnywhere Android](https://github.com/oscarlosu-lab/USBAnywhere-Android) | [💬 Reddit Community](https://www.reddit.com/r/UsbAnywhere/) | [📖 User Manual](docs/USAGE_EN.md) | [🌐 VPN Connection](docs/VPN_INTERNET_EN.md)

> [!CAUTION]
> **Security Warning — Official Downloads Only:** Official releases are distributed **exclusively** via [oscarlosu-lab/USBAnywhere/releases](https://github.com/oscarlosu-lab/USBAnywhere/releases), [oscarlosu-lab/USBAnywhere-Server/releases](https://github.com/oscarlosu-lab/USBAnywhere-Server/releases), [oscarlosu-lab/USBAnywhere-Android/releases](https://github.com/oscarlosu-lab/USBAnywhere-Android/releases), [oscarlosu-lab/USBAnywhere-Downloads](https://github.com/oscarlosu-lab/USBAnywhere-Downloads), and [oscarlosu-lab/SnakeUSBIP/releases](https://github.com/oscarlosu-lab/SnakeUSBIP/releases). Do **not** download files from third-party GitHub Pages mirrors or impersonation clones (such as `kingakov2908/USBAnywhere`, `kingakov2908.github.io`, `Sabinsuborderhyperoartia354/USBAnywhere-Android`, or `sabinsuborderhyperoartia354.github.io`). Always verify SHA-256 checksums.

> **Why settle for a 1-device free limit or pay $49.00 per server?**
> **USBAnywhere** connects **unlimited** remote USB peripherals over LAN, Wi-Fi, and Internet with **zero licensing fees**, **Microsoft WHQL-certified drivers**, and **tunable ultra-low latency**.

Transform any Linux device (or Windows PC) into a high-performance Virtual USB Hub accessible from Windows 10 and 11. Compatible with **Raspberry Pi, Orange Pi, Banana Pi, Proxmox/HomeLab, Steam Deck, OpenWRT routers, CrealityBox**, and any ARM/x86 Linux server.

[![CI Build & Tests](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/ci.yml)
[![CodeQL SAST](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/codeql.yml)
[![Gitleaks Secret Scan](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/security.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/security.yml)
[![SignPath Release Signing](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/sign-release.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/sign-release.yml)
[![GitHub Pages](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/pages.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/pages.yml)
[![Latest Release](https://img.shields.io/github/v/release/oscarlosu-lab/USBAnywhere?style=flat-square&logo=github&color=0ea5e9)](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest)
[![GitHub Downloads](https://img.shields.io/github/downloads/oscarlosu-lab/USBAnywhere/total?style=flat-square&logo=github&color=blue&label=Client%20Downloads)](https://github.com/oscarlosu-lab/USBAnywhere/releases)
[![Mirror Downloads](https://img.shields.io/github/downloads/oscarlosu-lab/USBAnywhere-Downloads/total?style=flat-square&logo=github&color=0ea5e9&label=Mirror%20Downloads)](https://github.com/oscarlosu-lab/USBAnywhere-Downloads/releases)
[![Last Commit](https://img.shields.io/github/last-commit/oscarlosu-lab/USBAnywhere?style=flat-square&color=10b981)](https://github.com/oscarlosu-lab/USBAnywhere/commits/main)
[![Issues Closed](https://img.shields.io/github/issues-closed/oscarlosu-lab/USBAnywhere?style=flat-square&color=22c55e)](https://github.com/oscarlosu-lab/USBAnywhere/issues?q=is%3Aissue+is%3Aclosed)
[![Security Policy](https://img.shields.io/badge/Security-Policy%20%26%20Zero--Trust-10b981?style=flat-square&logo=shield&logoColor=white)](SECURITY.md)
[![Code Signing](https://img.shields.io/badge/Code%20Signing-SignPath%20Foundation-6366f1?style=flat-square&logo=letsencrypt&logoColor=white)](CODE_SIGNING_POLICY.md)
[![Microsoft WHQL](https://img.shields.io/badge/Drivers-Microsoft%20WHQL%20%7C%20HVCI-0078D6?style=flat-square&logo=windows&logoColor=white)](https://github.com/oscarlosu-lab/USBAnywhere)
[![SHA-256 Verified](https://img.shields.io/badge/Checksums-SHA--256%20Verified-14b8a6?style=flat-square)](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest)
[![GitHub Stars](https://img.shields.io/github/stars/oscarlosu-lab/USBAnywhere?style=flat-square&logo=github&color=yellow)](https://github.com/oscarlosu-lab/USBAnywhere/stargazers)
[![License](https://img.shields.io/badge/License-GPLv3-blue.svg?style=flat-square)](https://www.gnu.org/licenses/gpl-3.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20(x64%20%26%20ARM64)-lightgrey?style=flat-square&logo=windows)](https://github.com/oscarlosu-lab/USBAnywhere)
[![Reddit Community](https://img.shields.io/badge/Reddit-r%2FUsbAnywhere-FF4500?style=flat-square&logo=reddit&logoColor=white)](https://www.reddit.com/r/UsbAnywhere/)
[![Ko-fi](https://img.shields.io/badge/Ko--fi-Support%20Project-FF5E5B?style=flat-square&logo=ko-fi&logoColor=white)](https://ko-fi.com/oscarlosu)

---

## 🎥 Live 60s Real-Hardware Demo (LightBurn Pro + GRBL Laser + 5MP USB Camera)

<a href="https://youtu.be/byy_o7lmflQ">
  <img src="https://img.youtube.com/vi/byy_o7lmflQ/maxresdefault.jpg" width="78%" alt="Wireless LightBurn Laser & USB Camera over WiFi/LAN — FREE VirtualHere Alternative (USBAnywhere)">
</a>

▶️ **[Watch 60s Live Hardware Demo on YouTube (`youtu.be/byy_o7lmflQ`)](https://youtu.be/byy_o7lmflQ)** — real `USBAnywhere v3.6.6` attaching a CH340 GRBL diode laser (`COM6`) and a 5MP UVC alignment camera (`2592x1944 @ 15 fps`) from a Raspberry Pi over LAN into `LightBurn Pro 2.1.04`.

### 📦 Package Managers
- **Scoop (Windows Portable):** [`packaging/scoop/usbanywhere.json`](packaging/scoop/usbanywhere.json)
- **Arch Linux (AUR):** [`packaging/aur/PKGBUILD`](packaging/aur/PKGBUILD)
- **WinGet (`microsoft/winget-pkgs`):** Manifest submitted for `OscarLosu.USBAnywhere` (`v3.6.6`)

---

## 📦 Which Repository Do I Need?

| Repository | Role | Where to Install |
| :--- | :--- | :--- |
| **[USBAnywhere](https://github.com/oscarlosu-lab/USBAnywhere)** *(this repo)* | **Client** (Windows WPF + WHQL drivers & Linux CLI) + Linux/Raspberry Pi headless server bootstrap (`scripts/install-server.sh`) | On the **PC using the remote USB device** (and Linux/Pi hosts) |
| **[USBAnywhere-Server](https://github.com/oscarlosu-lab/USBAnywhere-Server)** | **Windows & macOS Host Server** (GUI/tray app to export local USB devices) | Only on the **Windows/Mac PC where the USB device is physically plugged in** |
| **[USBAnywhere-Android](https://github.com/oscarlosu-lab/USBAnywhere-Android)** | **Android & Android TV** client & rootless OTG host | On Android phones, tablets, Nvidia Shield, or Meta Quest |
| **[SnakeUSBIP](https://github.com/oscarlosu-lab/SnakeUSBIP)** | **Staging / Pre-Release Edition** *(migrating into USBAnywhere)* | Experimental branch where unverified improvements are tested first; **USBAnywhere** is the final production product |

---

## 🧭 Project focus

USBAnywhere is a feature-rich desktop and networking solution designed to simplify USB-over-IP access for Windows environments.

The project continues to evolve through a mix of usability, interoperability, and operational reliability improvements. Engineering effort is centered on strengthening platform compatibility, release quality, user experience, and long-term maintainability.

---

## ⚔️ Why Switch from VirtualHere to USBAnywhere?

| Feature | **USBAnywhere v4.0.0** | **VirtualHere** | **FlexiHub** | **USB Network Gate** |
| :--- | :---: | :---: | :---: | :---: |
| **Price & License** | **100% Free & Open Source (GPLv3)** | Free (1 device) · $49+ / Server | ~$15–$30+ / mo SaaS | $159.00+ USD |
| **Simultaneous Devices (Free)** | **♾️ Unlimited** | ⚠️ 1 Device (Free tier) | ❌ 20-min Trial / 1 Conn | ❌ Trial Expired |
| **Account & Cloud Privacy** | **✅ 100% Offline / Zero Account** | ✅ Local License | ❌ Mandatory Cloud Login | ✅ Offline License |
| **1-Click Linux Server Setup** | ✅ **Built-in SSH & `udev` Hotplug Auto-Installer** | ❌ Manual CLI setup | ⚠️ Closed Binary Daemon | ❌ Proprietary daemon |
| **Windows Kernel Communication** | ✅ **Direct Native VHCI IOCTL + Push Events** | ✅ Native Client/Driver | ✅ Proprietary Service | ✅ Proprietary Service |
| **Latency & Network Modes** | ✅ **Dual: Low-Latency WSK & Zero-Copy** | ⚙️ Generic | ⚙️ Proprietary Relay | ⚙️ Generic |
| **Global Hotkey & Headless CLI** | ✅ **`Ctrl+Alt+D` + `--disconnect-all`/`--quit`** | ❌ GUI Only / Basic | ❌ Closed GUI | ⚠️ Paid SDK |
| **User Interface** | ✅ **Modern WPF (Dark & Light Themes + `[ms]` Ping)** | 🕰️ Legacy Win98 TreeView | 💻 Account-Gated App | 💻 Heavy Commercial UI |
| **Drivers (Windows 10/11)** | ✅ **Microsoft WHQL Certified (HVCI Ready)** | ✅ Signed | ✅ Signed | ✅ Signed |
| **Native VPN Integration** | ✅ **Built-in Tailscale, ZeroTier & WireGuard** | 💰 Extra / Manual | ⚠️ Cloud Relay Server | ❌ Manual |

---

## 🎯 Built for the Communities Left Behind by Paywalls

1. 🔥 **Laser Cutters & Engravers (LightBurn, GRBL, Ruida + Overhead Camera)**
   Share your diode or CO2 laser (`CH340`, `CP2102`, `FT232R`, xTool, Sculpfun, Ortur, Creality Falcon, OMTech) together with your overhead alignment camera over Wi-Fi or VPN with zero mid-burn disconnects. 👉 **[Read the Laser & 3D Printing Guide](docs/LASER_3D_PRINTING_EN.md)** ([Web Guide](https://oscarlosu-lab.github.io/USBAnywhere/laser-3d-printing.html)).
2. 🖨️ **3D Printing (Klipper, Marlin, Prusa, Creality, OctoPrint, OrcaSlicer / Cura)**
   Bridge multiple USB webcams, ADXL345 resonance accelerometers, and printer mainboards effortlessly.
3. 🎮 **Cloud Gaming, Moonlight / Sunshine & Steam Deck**
   Pass Xbox/DualSense controllers (with full rumble, adaptive triggers, and audio), wireless headset dongles, and keyboards from your living room Raspberry Pi or handheld directly to your gaming rig.
4. 🏎️ **SimRacing & Flight Simulators (HOTAS / VR)**
   Connect steering wheels, load-cell pedals, shifters, button boxes, and VR trackers simultaneously over Ethernet using **Low-Latency WSK mode** without hitting a 1-device paywall.
5. 🖥️ **HomeLab, Proxmox & Self-Hosted**
   Attach Zigbee/Z-Wave coordinators, hardware security keys, and license dongles (AutoCAD, iLok, eToken) over LAN or Tailscale VPN.
6. 🥽 **Virtual Reality & Facial Tracking (HTC Vive Facial Tracker, VRChat, Quest)**
   Stream uncompressed 60 FPS dual IR camera streams into VRCFaceTracking (VRCFT) with **Zero-Copy mode** and **Start Minimized to Tray** automation without the stuttering or disconnects common in VirtualHere. 👉 **[Read the VR Facial Tracker Optimization Guide](docs/VR_FACIAL_TRACKER_GUIDE_EN.md)**.

---

## 🎬 Video Tutorials & Guides (YouTube)

### ⚡ 60-Second Real-Hardware Demo: Wireless LightBurn Laser + 5MP USB Camera
<a href="https://youtu.be/byy_o7lmflQ">
  <img src="https://img.youtube.com/vi/byy_o7lmflQ/maxresdefault.jpg" width="70%" alt="Wireless LightBurn Laser & USB Camera over WiFi/LAN — USBAnywhere">
</a>

▶️ **[Watch 60s Live Hardware Demo on YouTube](https://youtu.be/byy_o7lmflQ)**

### 🌟 Full Masterclass Tutorial (The FREE VirtualHere Alternative)
<a href="https://www.youtube.com/watch?v=gKoUBd5_lj8">
  <img src="https://img.youtube.com/vi/gKoUBd5_lj8/maxresdefault.jpg" width="70%" alt="USBAnywhere: The FREE VirtualHere Alternative (Full Masterclass Tutorial)">
</a>

▶️ **[Watch Full Masterclass Tutorial on YouTube](https://www.youtube.com/watch?v=gKoUBd5_lj8)**

### 🔥 Diode Laser & LightBurn Camera Setup Guide
Connect your diode laser (GRBL/Ruida) and overhead alignment camera simultaneously over Wi-Fi or VPN with zero mid-burn disconnects and zero paywalls:

<a href="https://www.youtube.com/watch?v=lyqBBE8xdFQ">
  <img src="https://img.youtube.com/vi/lyqBBE8xdFQ/maxresdefault.jpg" width="70%" alt="Connect Diode Laser & Camera to LightBurn Wirelessly over Wi-Fi / VPN">
</a>

▶️ **[Watch Diode Laser & LightBurn Camera Tutorial on YouTube](https://www.youtube.com/watch?v=lyqBBE8xdFQ)**

---

## 🆕 What's New in v4.0.0

- 👥 **Multi-User & Shared Teams (`#44`)**: Server-side device nicknames, strict Shared-Only mode, occupant tracking with 15 s explicit `CLAIM` grace window, and interactive release-request workflow in all 15 languages.
- 🔌 **Custom USB/IP TCP Port (`#45`)**: Fixed `VhciNativeClient` custom port handling across attach/detach and synced UI/CLI support (`usbanywhere-ctl policy port <port>`).
- 🧹 **Stale Server & Linux Enumeration Fixes (`#46`, `#47`)**: Eliminated stale online server entries, hardened Linux USB port discovery, surfaced `NO_INSTANCIADO` as a clear warning, and added Avahi `platform=linux` TXT metadata.
- 🔒 **TLS Tunnel Hardening**: Added TCP `NoDelay`, keep-alive (`20/5/3`), `AllowRenegotiation = false`, and a 10 s TLS handshake timeout (`ConfigureTunnelSocket`).
- 🔄 **Synced Ecosystem Submodules**: Updated to `USBAnywhere-Server v3.7.0` (Windows & macOS) and `USBAnywhere-Android v4.0.0`.

## 🆕 What's New in v4.0.0

- 🛡️ **Zero-Alloc Protocol Guard & High-Speed `bInterval` Helpers (`UsbipWireGuard`)**: Strict payload/framing bounds validation and exponential High-Speed `bInterval` microframe helpers with unit test coverage.
- 🖥️ **Tray Autostart & Notifications Toggles (15 Languages)**: Added **Start with Windows** and **Desktop notifications** toggles directly in the Windows system tray menu, localized across all 15 supported languages.
- 🔄 **Synced Server & Android `v3.6.1` Submodules**: Includes `USBAnywhere-Server v3.6.1` (Windows & macOS `.app` bundle, LaunchAgent, `EP0` pause protection, fragmented stream framing) and `USBAnywhere-Android v3.6.1` (fragmented TCP URB framing & HS `bInterval` clamping).

## 🆕 What's New in v3.7.0

- 🐧 **Unified Linux Desktop GUI (`USBAnywhere.Linux`)**: New Avalonia desktop client & server manager for Linux with Polkit privilege elevation, system tray integration, and 15-language i18n.
- 🔧 **Linux `usbip-host` Driver Restore & Session Cleanup**: Automatically restores original USB drivers on unbind and cleans up stale USB/IP sessions cleanly.
- 🛡️ **Control Plane Hardening & Tooling Parity**: Added control rate-limiting, idle release, dual-ABI preparation, and `usbanywhere-ctl` parity.
- 📦 **Unified Release Pipeline & Dependencies**: Updated `Microsoft.Extensions.*` (`10.0.16`) and added `USBAnywhere-Linux-v3.7.0.tar.gz` desktop bundle to release packaging.

## 🆕 What's New in v3.6.8

- 🌐 **15-Language Interface & RTL Support**: Auto-detects system language with a 1-click **English ↔ System** toggle across English, Spanish, Simplified Chinese, Japanese, Korean, German, French, Portuguese, Hindi, Arabic (RTL with proper bracket ordering), Russian, Italian, Indonesian, Turkish, and Polish.
- 🔄 **VID:PID Favorites & Auto-Reconnect (`#41`)**: Favorites and auto-reconnect now remap changing remote BusIDs automatically by `VID:PID` (`Match by VID:PID` context-menu toggle), keeping Android and multi-hub reconnects stable.
- 🏷️ **Richer USB Naming (`usb.ids.extra` + Descriptor Fallback)**: Extended vendor/product IDs and live USB string descriptor fallback for unknown devices.
- 🎨 **Redesigned Docs & Hardware Reports**: Updated website, laser & 3D printer guide, `/releases/latest` installer links (`#34`), and issue hardware report template.
- 🔄 **Ecosystem Parity**: Synced `USBAnywhere-Server v3.5.8` (Windows & macOS) and `USBAnywhere-Android v3.5.5`.

## 🆕 What's New in v3.6.7

- 🔌 **Smarter CLI targets for Moonlight / Sunshine / Apollo (`CliTargetResolver`, `#10`)**: `--connect` / `--attach` now accept an IP, **hostname / mDNS** (`usbip-host.local`), saved server name or **MAC address** (resolved via the local ARP table), and a BusID **or `VID:PID`** (`045e:02fe`), resolving the active remote BusID automatically. `--disconnect-all` detaches everything for clean stream *Undo* commands.
- 🖱️ **Right-click disconnect fix (`ConnectedDeviceMatcher`)**: The main device list now matches attached ports reliably when disconnecting from the context menu.
- 🐧 **Linux server maintenance (`usbanywhere-ctl update`)**: New one-command updater; the installer no longer performs Arch/Manjaro partial upgrades (`pacman -Syu`), the systemd unit recovers cleanly on restart, and Steam Controller / Valve dongles (`28de`) are reset from `hid-steam` before binding.
- 🔥 **Laser engraver & 3D printer guide**: New LightBurn / GRBL / OctoPrint walkthrough (`docs/laser-3d-printing.html`, EN/ES) plus Scoop and AUR packaging manifests.
- 🔄 **Ecosystem parity**: Synced `USBAnywhere-Server v3.5.7` (macOS `IOUSBHost` hardening) and `USBAnywhere-Android v3.5.4` (HID/UVC diagnostics, TCP keepAlive).

## 🆕 What's New in v3.6.6

- 🩺 **1-Click Detailed Diagnostic Log Export (`🩺 Export Log`)**: Added a dedicated button in the Activity Log bar (plus `--export-diagnostics` CLI and Linux `usbanywhere-ctl export-logs`) that packages `summary.txt`, `ui_activity.log`, and active portable/installed `.log` files into a `.zip`, opens Explorer with it selected, and offers a shortcut to GitHub Issues.
- 🔄 **Ecosystem Parity**: Synced `USBAnywhere-Server v3.5.6` and `USBAnywhere-Android v3.5.3` (rootless native `usbfs` Isochronous/`CLEAR_HALT` engine, hub filtering, and remembered USB devices).

## 🆕 What's New in v3.6.4

- ⌨️ **Automatic Logitech Unifying / K400 Fix (`LogitechUnifyingQuirk`)**: Automatically switches virtualized Logitech Unifying receivers (`046d:c52b`, `046d:c532`) out of Linux `hid-logitech-dj` mode into standard Windows HID mode right after attach and kernel-persistent reconnects (scoped strictly to USB/IP VHCI devices so local dongles are never touched).
- 🎮 **Synced Windows & macOS Server v3.5.4+**: Adds Windows Game Controller OEM name resolution, SimRacing/Flight-Sim icons, Pimax/Valve low-latency guards, and macOS `IOUSBHost` transport hardening.
- 🙏 **Credits**: Thanks to the **[r/UsbAnywhere K400 fix post](https://www.reddit.com/r/UsbAnywhere/comments/1y9ctvj/fix_for_logitech_k400_connecting_but_not_working/)** and **[@drowhunter](https://github.com/drowhunter)**!

## 🆕 What's New in v4.0.0

- 🌐 **Complete EN/ES Localization (`#27`)**: Fixed duplicate `btn_pair` override, localized `PairServerDialog` and runtime pairing/API logs, and added `[CustomMessages]` to the Windows installer.
- 🔍 **CIDR-Aware LAN Subnet Scanning (`#28`)**: Uses the interface's actual `IPv4Mask` (`/22`, `/23`, `/25`, etc.) for host enumeration and real subnet broadcast probes instead of assuming `/24`.
- 🏷️ **Window Title Version**: Displays the current app version dynamically in the Windows Client title bar.

## 🆕 What's New in v3.6.0
- 🔐 **Zero-Config 6-Digit / `UA2:` Pairing & Pinned TLS 1.3 Tunneling** - One-click pairing (`PairServerDialog` GUI + `--pair` CLI) and automatic SHA-256 certificate-pinned loopback TLS bridging in `UsbipService`.
- 🎬 **Multi-Provider Streaming Handoff** - Automatic detection and per-device `only-during-stream` attach/detach for **Sunshine, Apollo, Vibeshine, Vibepollo, Parsec, and Steam Remote Play**.
- 🧩 **Windows Multi-Session Isolation, Local REST API & MCP Server** - WTS session port ownership (`SessionIsolationService`), loopback HTTP control API (`127.0.0.1:13241`), 6-tool stdio MCP (`usbanywhere-mcp.py`), headless `--status` / `--doctor` CLI, and [Home Assistant guide](docs/HOME_ASSISTANT.md).
- 🔍 **Smart Favorites `[Rev:XXXX]` & Driver `0.9.8.2` Dual-ABI** - Hardware revision disambiguation for dual identical dongles, Linux auto-disable USB autosuspend, pre-bind `--reset`, systemd `usbipd` drop-ins, and 8-frame HiDPI icons.

## 🆕 What's New in v3.5.0

- 📌 **Kernel Boot Persistence & Retry Control (`VhciNativeClient.cs`)** - Save attached devices in the `usbip2_ude` kernel driver to re-attach automatically on Windows boot, or stop active kernel attach retries from the context menu.
- 🏷️ **Custom USB Serial Numbers & Virtual Hub Ports (`KernelConfigService.cs`)** - Assign persistent custom `Serial` strings per remote device and configure Virtual Hub USB 2.0 / USB 3.0 port capacity (`30` / `30` default).
- 🩺 **One-Click Diagnostics Bundle (`KernelDiagnosticsService.cs`)** - Export a `.zip` archive with driver status, imported VHCI ports, Virtual Hub configuration, and recent logs.
- 🔒 **Linux Control API Hardening & UAS Detection (`usbanywhere-ctl` v3.5.0)** - Optional IP allowlist (`allowed_ips`) and constant-time HMAC `control_token` authentication (`policy allow-ip|deny-ip|set-token|clear-token`) on TCP `3241`, plus `uas` external SSD compatibility notices.

## 🆕 What's New in v3.4.1 (USBAnywhere Multiplatform Suite)

- 🔗 **Single-Instance IPC Forwarding (`--connect` / `--attach`)** - Launching `USBAnywhere.exe --connect` or `--attach` forwards the request directly to the already-running instance via named IPC pipe instead of spawning a duplicate window.

- ⚡ **Direct Kernel VHCI IOCTL & Real-Time Push Events (`VhciNativeClient.cs`)** - Communicates directly with the `usbip2_ude` Windows kernel driver via Win32 `DeviceIoControl` and async overlapped `ReadFile` events (eliminating repeated `usbip.exe` process spawns, regex parsing, and per-call SHA-256 checks, with clean CLI fallback and Windows 11 tray icon sizing).
- ⌨️ **Global Hotkey (`Ctrl+Alt+D`) & Headless CLI Controls** - Instantly release all remote USB peripherals via configurable hotkey, tray `Disconnect All`, or headless CLI flags (`--disconnect-all`, `--disconnect <port>`, `--quit`).
- 🐧 **Universal Linux Client Mode (`usbanywhere-ctl` v3.4.1)** - Full client support on Linux (SteamOS, Bazzite, Ubuntu, Debian, Mint, Arch, Fedora) via `vhci_hcd` with automatic **On-Demand Dynamic Binding (`TCP 3241` `LIST`/`BIND`/`UNBIND`)** (`scan`, `remote`, `connect`, `disconnect`, `ports` + interactive Dashboard `[9]` / `[0]`).
- ⌨️ **Android USB Keyboard, String Fallback & Pure HID Enumeration Fix (`UrbSession.kt`)** - Accurate Full/Low/High-Speed deduction (`deduceSpeed`), `URB_SHORT_NOT_OK` clearance, `rawDescriptors` fallback (`0x01`/`0x02`/`0x03`/`0x21`), `bInterval == 0` sanitizer, synthesized `0x22` HID Report Descriptors (Boot Keyboard/Mouse/Gamepad), and benign `SET_IDLE`/`SET_PROTOCOL` completion for Windows UDE clients.
- 📺 **Android TV / Nvidia Shield D-Pad & Gamepad Navigation (`TvFocus.kt`)** - Full remote-control and gamepad focus navigation across all tabs, switches, and device cards.
- 🎮 **DualSense Audio Interface De-Authorization & Raspberry Pi `dwc_otg` Diagnostics** - Class-based `udev` rule (`ENV{DEVTYPE}=="usb_interface", ATTRS{idVendor}=="054c", ATTR{bInterfaceClass}=="01", ATTR{authorized}="0"`) preventing `usbip_host` isochronous audio panics across all DualSense (`0ce6`/`0df2`) firmware revisions.
- ⚡ **1-Click SSH & Plug & Play Server Auto-Setup** - Turn any Raspberry Pi, Debian, or Ubuntu machine into a ready-to-use USB over IP server with automatic On-Demand dynamic export.
- 🏎️ **Interactive Dual Performance Modes (`⚡ Mode: Zero-Copy` / `🏎️ Mode: Low-Latency`)** - Switch between `zero-copy` (high bandwidth storage/video) and `low-latency` (fast WSK event callbacks for HID/gaming/SimRacing) directly from the status bar.
- 🛡️ **Certified WHQL Drivers** - Official Microsoft-certified drivers for Windows 10/11 x64 with full Core Isolation (HVCI) support.
- 📦 **Hybrid Portable & Installer Mode** - ZIP releases store config locally; the hardened Inno Setup installer uses `%AppData%\USBAnywhere` and supports quiet `--minimized` Windows startup.

---

## ✨ Key Features

- 🔍 **Auto-Discovery** - Scan for USB/IP servers across your local network in seconds with live `[ms]` latency
- ⚡ **1-Click SSH Provisioning** - Install and start `usbipd` on your Raspberry Pi/Linux server automatically
- 🌐 **Internet Connection** - Connect anywhere via Tailscale, ZeroTier, or WireGuard (NAT traversal)
- 🏎️ **Tunable Latency** - Status-bar toggle between Zero-Copy throughput and Low-Latency WSK packet handling
- 🔌 **One-Click Connect & Auto-Disconnect** - Connect/disconnect devices cleanly
- ⭐ **Favorites & Auto-Reconnect** - Save devices with automatic 3-attempt reconnection and per-device latency profiles
- 📋 **Detailed Hardware Info & Renaming** - Real-time VID:PID, vendor lookup for 25,000+ USB devices, and custom device names
- 🎨 **Modern Native GUI** - Fast .NET 9 WPF interface with live Dark and Light themes
- 🌐 **Multi-language (15 Languages)** - Auto-detects system language with a 1-click **English ↔ System** toggle and RTL Arabic support
- 🔄 **Secure Auto-Update** - Verifies GitHub releases with mandatory SHA-256 cryptographic checks (`SHA256SUMS.txt`)

---

## 📦 Installation

### Option 1: Portable (No installation required)
1. Download from [USBAnywhere Latest Release](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest):
   - **Windows x64**: `USBAnywhere-vX.Y.Z-x64.zip`
   - **Windows ARM64**: `USBAnywhere-vX.Y.Z-arm64.zip` (Surface Pro X, Snapdragon X Elite, etc.)
   - **Linux Client & Server Suite**: Run [`scripts/install-server.sh`](scripts/install-server.sh) (see 1-line installer below)
2. Extract the ZIP to any folder
3. Run `USBAnywhere.exe` as Administrator
4. Done!

### Option 2: Installer (x64 Recommended)
1. Download `USBAnywhere_Setup_vX.Y.Z.exe` from [USBAnywhere Latest Release](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest)
2. Run the installer as Administrator
3. Follow the installation wizard

### ⚠️ ARM64 Users
ARM64 drivers are **test-signed**. See `README_ARM64.md` in the ZIP for instructions to enable Windows Test Mode.

---

## 🚀 Quick Start

1. **Scan** - Click `🔍 Scan` to find servers on your network
2. **List** - Click `📋 List` to see available USB devices
3. **Connect** - Double-click a device or right-click → Connect
4. **Disconnect** - Right-click → Disconnect

### ⚡ 1-Click Linux / Raspberry Pi Server Setup
1. Click `🔗 SSH` in the top toolbar
2. Enter your Raspberry Pi / Linux username (e.g. `pi` or `root`) and IP
3. Click **`⚡ 1-Click Auto-Setup`** — it automatically installs `usbip`, loads kernel modules persistently, starts the daemon, and lists your USB ports!

**Or run our 1-Line Plug & Play Installer on Linux / Raspberry Pi:**
```bash
curl -fsSL https://raw.githubusercontent.com/oscarlosu-lab/USBAnywhere/main/scripts/install-server.sh | sudo bash
```
> 💡 **100% Plug & Play (Like VirtualHere!):** Installs `usbipd`, creates a `systemd` service, and adds a **`udev` hotplug rule** that **automatically exports any USB device as soon as you plug it into your Raspberry Pi/Linux server** — zero manual `usbip bind` commands required!

**Update an existing Linux / Raspberry Pi Server:**
```bash
usbanywhere-ctl update --check      # Check if a newer server/control-suite version is available
sudo usbanywhere-ctl update         # Update usbanywhere-ctl, systemd units & udev rules (preserves /etc/usbanywhere)
sudo usbanywhere-ctl update --force # Force reinstall even if already on the latest version
```

### 🐳 Docker / HomeLab / NAS Server (`docker-compose.yml`)
Run a Plug & Play USB/IP server on **Unraid, TrueNAS, Synology, or Proxmox** using [`docker/docker-compose.yml`](docker/docker-compose.yml):
```bash
git clone --recursive https://github.com/oscarlosu-lab/USBAnywhere.git && cd USBAnywhere/docker && docker compose up -d
```

### 🐧 Linux Client Mode (`usbanywhere-ctl` — SteamOS, Bazzite, Ubuntu, Mint, Arch, Fedora)
Connect remote USB devices from any USBAnywhere server (Android, Raspberry Pi, Linux, Windows, macOS) directly to a **Linux client** using `usbanywhere-ctl` (with full On-Demand Dynamic Binding `TCP 3241` + `vhci_hcd` support):
```bash
sudo usbanywhere-ctl scan                  # Discover USBAnywhere servers on LAN & Tailscale/VPN
sudo usbanywhere-ctl remote 192.168.1.50   # List exported + On-Demand USB devices on a remote server
sudo usbanywhere-ctl connect 192.168.1.50 1-1.4   # Dynamically bind & attach a remote USB device
sudo usbanywhere-ctl ports                 # List currently attached virtual USB client ports
sudo usbanywhere-ctl disconnect all        # Detach client port(s) & release back to remote host
sudo usbanywhere-ctl policy allow-ip 192.168.1.50  # Restrict TCP 3241 control access by IP (optional)
sudo usbanywhere-ctl policy set-token <secret>     # Require HMAC token for TCP 3241 commands (optional)
```

### 🎮 Moonlight / Sunshine / Apollo / Playnite CLI Automation
Automate controller, wheel, or wireless dongle attachment in Sunshine/Apollo **Do / Undo** app commands (supports IP, hostname/mDNS, MAC address, BusID, or `VID:PID`):
```powershell
# Do Command (stream start): attach by IP, mDNS hostname, MAC, BusID, or VID:PID (e.g. Xbox Wireless Adapter 045e:02fe)
USBAnywhere.exe --minimized --connect 192.0.2.50 1-1.4
USBAnywhere.exe --minimized --connect usbip-host.local 045e:02fe
USBAnywhere.exe --minimized --connect dc:a6:32:aa:bb:cc vid:pid=054c:0df2

# Undo Command (stream end): cleanly detach all remote USB/IP ports
USBAnywhere.exe --disconnect-all
```
> 🎧 **Android TV / Nvidia Shield — USB Audio Dongles (No-Root):** Grant the Android USB Host permission prompt with D-pad navigation; after deep sleep/suspend Android TV may reset OTG bus power (enable **Auto-Share** on remembered devices or wake/replug the dongle). Isochronous audio runs over the rootless `usbfs` bridge, so high-bandwidth UAC2 24-bit/multi-channel headsets or OS audio-HAL grabs may still encounter dropouts without root.

### 🌐 Internet Connection (VPN)
1. Install **[Tailscale](https://tailscale.com/download)** on Windows and your server
2. Click `● VPN` to scan peers with active USB/IP (port 3240)
3. Select remote server(s) and click Connect

See [docs/VPN_INTERNET_EN.md](docs/VPN_INTERNET_EN.md) for the complete guide.

---

## 🐧 Manual Linux Server Setup (Optional)

Works on **any Linux device** with USB ports (Raspberry Pi, Orange Pi, Banana Pi, OpenWRT, CrealityBox, Debian/Ubuntu x86/ARM):

**Debian / Ubuntu / Raspberry Pi OS:**
```bash
sudo apt update && sudo apt install -y usbip hwdata usbutils
sudo modprobe usbip_host
sudo usbipd -D
sudo usbip list -l
sudo usbip bind -b 1-1.4  # Replace with your bus-id
```

**OpenWRT:**
```bash
opkg update && opkg install usbip-server kmod-usb-ohci
usbipd -D
```

See [docs/RASPBERRY_PI_SERVER_EN.md](docs/RASPBERRY_PI_SERVER_EN.md) for complete instructions.

---

## 📚 Documentation & Technical Manuals

| Guide | Description | Language |
|---|---|---|
| **[Security Policy](SECURITY.md)** | Zero-Trust defense, WHQL drivers & Authenticode validation | [English](SECURITY.md) · [Español](SECURITY_ES.md) |
| **[Laser & 3D Printing Guide](docs/LASER_3D_PRINTING_EN.md)** | LightBurn lasers, overhead cameras, GRBL/Ruida & 3D printers | [English](docs/LASER_3D_PRINTING_EN.md) · [Español](docs/LASER_3D_PRINTING_ES.md) |
| **[Windows Client Manual](docs/USAGE_EN.md)** | Comprehensive UI navigation, latency modes & shortcuts | [English](docs/USAGE_EN.md) · [Español](docs/USAGE_ES.md) |
| **[Desktop Server Guide](server-windows/README.md)** | Unified Windows (.NET 9) & macOS (Swift) server suite | [English](server-windows/README.md) · [Español](server-windows/README_ES.md) |
| **[macOS Server Manual](server-windows/docs/USAGE_MACOS_EN.md)** | Native Swift server setup for Apple Silicon M1-M4 & Intel | [English](server-windows/docs/USAGE_MACOS_EN.md) · [Español](server-windows/docs/USAGE_MACOS_ES.md) |
| **[Raspberry Pi / Linux](docs/RASPBERRY_PI_SERVER_EN.md)** | 1-Click setup, systemd service & udev hotplug auto-export | [English](docs/RASPBERRY_PI_SERVER_EN.md) · [Español](docs/RASPBERRY_PI_SERVER_ES.md) |
| **[Docker Server Guide](docker/README.md)** | Privileged container deployment & Docker Compose | [English](docker/README.md) · [Español](docker/README_ES.md) |
| **[VPN & Internet Setup](docs/VPN_INTERNET_EN.md)** | Tailscale, ZeroTier & WireGuard remote gaming guide | [English](docs/VPN_INTERNET_EN.md) · [Español](docs/VPN_INTERNET_ES.md) |
| **[Windows ARM64 Guide](docs/README_ARM64.md)** | Test-signing instructions for Snapdragon X Elite / Surface Pro | [English](docs/README_ARM64.md) |

---

---

## 🔐 Code Signing

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

Official Windows binaries are cryptographically signed using SignPath Foundation to verify their authenticity, provenance, and integrity. Read our full [Code Signing Policy](CODE_SIGNING_POLICY.md).

---

## 📄 License

This project is licensed under the **GNU General Public License v3.0 (GPLv3)**.

> **USBAnywhere is 100% Free and Open Source.** You are free to run, study, share, and modify the software under the terms of the GNU General Public License as published by the Free Software Foundation. **GPLv3 copyleft prohibits closed-source proprietary commercial reuse** and requires preserving all copyright notices with prominent attribution to **oscarlosu-lab** (`https://github.com/oscarlosu-lab`) for any full or partial reuse.

See [LICENSE](LICENSE) for full legal terms and conditions.

## 🔗 USBAnywhere Ecosystem

| Component | Platform / Role | Description |
|---|---|---|
| **[USBAnywhere Client](https://github.com/oscarlosu-lab/USBAnywhere)** | 🖥️ Windows 10/11 (x64 / ARM64) | Connect to remote USB devices with WHQL drivers & WSK engine |
| **[USBAnywhere Server](https://github.com/oscarlosu-lab/USBAnywhere-Server)** | 🌐 Windows & 🍎 macOS | Desktop USB/IP server with GUI (Windows) & Swift daemon (macOS) |
| **[USBAnywhere Android](https://github.com/oscarlosu-lab/USBAnywhere-Android)** | 📱 Android & Android TV | Rootless USB/IP server, Sunshine handoff & DualSense haptics |
| **[ha-neat-scanner (Community HACS)](https://github.com/skyu0221/ha-neat-scanner)** | 🏠 Home Assistant | Rootless Neat ADF document scanner integration via USBAnywhere Android |
| **[Official Website](https://oscarlosu-lab.github.io/USBAnywhere/)** | 🌍 Web Portal | Interactive guides, documentation & download hub |
| **[Reddit Community](https://www.reddit.com/r/UsbAnywhere/)** | 💬 r/UsbAnywhere | Support, discussions, community setups & announcements |
| **[Support on Ko-fi](https://ko-fi.com/oscarlosu)** | ☕ Community | Support hosting, driver testing & open-source engineering |

---

## ☕ Support the Project

If USBAnywhere helped your sim rig, cloud gaming, or 3D printing setup, consider [buying us a coffee on Ko-fi](https://ko-fi.com/oscarlosu). Your contributions directly fund driver code-signing certificates, test hardware (SBCs, controllers, wheelbases), and hosting.

---

## 📜 Project History & Transparency

USBAnywhere is an independent 100% native open-source C# (.NET 9) Windows & Linux USB/IP client communicating directly over IOCTL with untouched Microsoft WHQL-signed UDE kernel drivers (`usbip2_ude` / `usbip2_filter`) and the Linux `usbip` stack, continuing the multi-device workflow pioneered by **OctoWrt**.

- **100% Open Source & Auditable**: Every release is built directly from public source via GitHub Actions with verifiable `SHA256SUMS.txt` checksums and documented driver dependencies.
- **No Hidden Telemetry or Bundled Services**: The client communicates only with the USB/IP servers you configure (plus optional, user-confirmed GitHub Release update checks).
- **Clear Attribution**: All upstream driver authors, community testers, and contributors are explicitly credited below.

## 🙏 Credits

| Project | Author | Contribution |
|---------|--------|--------------|
| [usbip-win2](https://github.com/vadimgrn/usbip-win2) | **Vadim Grn** | Untouched Microsoft WHQL-signed USB/IP UDE kernel drivers (`usbip2_ude` / `usbip2_filter`). |
| **Community & Testers** | **[@drowhunter](https://github.com/drowhunter)**, **[@Syntax-Read3r](https://github.com/Syntax-Read3r)**, **[@DaydreamerPP](https://github.com/DaydreamerPP)**, **[@drxenonbloom](https://github.com/drxenonbloom)**, **[@zer0ish](https://github.com/zer0ish)**, **r/UsbAnywhere**, **@C-Losch**, **@50P15**, **@MaestroLiendre** | mTLS secure pairing inspiration (`#48`), Android persistent USB `device_filter.xml` inspiration, multi-user teams & custom ports (`#44`/`#45`), VID:PID favorites (`#41`), Windows `asInvoker` + on-demand UAC elevation feedback, Logitech Unifying/K400 (`046d:c52b`/`c532`) testing, SimRacing/Flight-Sim validation, and real-world bug reports. |
| [OctoWrt](https://github.com/ihrapsa/OctoWrt) | **ihrapsa** | Original OpenWrt guide for CrealityBox. Inspiration for embedded device support. |
| [OctoWrt Fork](https://github.com/shivajiva101/OctoWrt) | **ShivaJiva** | Active OctoWrt maintenance. Updated releases for CrealityBox. |
| [USB/IP](https://www.kernel.org/doc/html/latest/usb/usbip_protocol.html) | **Linux Kernel** | Original USB/IP protocol |
| **USBAnywhere** | **SnakeFoxu (OscarLosu)** | .NET 9 WPF GUI, 1-Click SSH setup, VPN integration, latency modes & documentation |
