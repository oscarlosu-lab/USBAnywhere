# 📖 USBAnywhere v4.0.1 User Manual

🌐 **Language / Idioma:** **English** | [Español](USAGE_ES.md)

## Main Interface

```
╔═════════════════════════════════════════════════════════════════════════╗
║ 🌐 USBAnywhere v3.0 — Virtual USB Hub      [🌙] [ENG] [⬆️ Update] 🟡🟢🔴║
╠═════════════════════════════════════════════════════════════════════════╣
║  Server:   ┌──────────────┐ ┌──────────┐┌────────┐┌──────┐┌──────────┐  ║
║            │198.51.100.50  │ │🔍 Scan   ││📋 List ││🔗 SSH││ ● VPN    │  ║
║            └──────────────┘ └──────────┘└────────┘└──────┘└──────────┘  ║
╠═════════════════════════════════════════════════════════════════════════╣
║  🖥️ USB Hubs (3)                                                        ║
║   ├─ 🖧 198.51.100.50 (2) [2ms]                                          ║
║   │   ├─ 🎮 1-1.2: Sony Corp. : DualSense Wireless Controller (054c:0ce6)║
║   │   └─ 🏎️ 1-1.4: Logitech, Inc. : G29 Driving Force Wheel (046d:c24f) ║
║   └─ 🖧 198.51.100.105 (1) [4ms]                                         ║
║       └─ 💾 2-1: SanDisk Corp. : Ultra Flair 64GB USB 3.0 (0781:5591)   ║
║                                                                         ║
║  ☑️ Connected Devices (1)                                               ║
║   └─ 🔌 Port 00: 1-1.2: DualSense Wireless Controller ← 198.51.100.50    ║
║                                                                         ║
║  ⭐ Favorites (2)                                                       ║
║   ├─ 🎮 1-1.2: DualSense Controller @ 198.51.100.50                      ║
║   └─ 🏎️ 1-1.4: G29 Driving Force @ 198.51.100.50                         ║
╠═════════════════════════════════════════════════════════════════════════╣
║ 📋 Activity Log                                               [Clear]   ║
╠─────────────────────────────────────────────────────────────────────────╣
║ [14:32:15] ☑ Connected: 1-1.2 from 198.51.100.50                         ║
║ [14:32:10] ℹ Scanning network...                                        ║
║ [14:32:12] ☑ 2 server(s) found                                          ║
╠═════════════════════════════════════════════════════════════════════════╣
║ ✓ Ready  [⚡ Mode: Zero-Copy]   Driver: Installed ✓ [Install][Uninstall] ║
╚═════════════════════════════════════════════════════════════════════════╝
```

### Title Bar (macOS style)
```
┌────────────────────────────────────────────────────────────────────────┐
│ 🌐 USBAnywhere v3.0 — Virtual USB Hub      [🌙] [ENG] [⬆️ Update] 🟡🟢🔴│
└────────────────────────────────────────────────────────────────────────┘
                                               │    │        │       │ │ │
                            Toggle Theme ──────┘    │        │       │ │ │
                            (Dark / Light)          │        │       │ │ │
                                     Language ──────┘        │       │ │ │
                                              Check Update ──┘       │ │ │
                                                       Minimize ─────┘ │ │
                                                       Maximize ───────┘ │
                                                       Close ────────────┘
```

### Server Panel
```
┌──────────────────────────────────────────────────────────────────────┐
│ Server:   [__198.51.100.50___] [🔍 Scan   ][📋 List][🔗 SSH][ ● VPN ] │
└──────────────────────────────────────────────────────────────────────┘
                │                    │          │        │       │
  Server IP     │    Search network ─┘          │        │       │
  (editable)    │    (scans subnet + [ms])      │        │       │
                │                               │        │       │
                │         List devices ─────────┘        │       │
                │         from current server            │       │
                │                                        │       │
                │              1-Click SSH Auto-Setup ───┘       │
                │              for Raspberry Pi / Linux          │
                │                                                │
                │                     Internet Connection ───────┘
                │                     (Tailscale/ZeroTier/WireGuard)
```

## Main Actions

### 🔍 Scan
Searches for USB/IP servers on your local network (port `3240`) and measures real-time TCP latency (`[2ms]`).

### 📋 List
Lists available USB devices across all discovered servers and the IP address entered in the text box.

### 🔗 SSH (& ⚡ 1-Click Auto-Setup)
Opens the SSH wizard for Raspberry Pi / Linux. Includes the **`⚡ 1-Click Auto-Setup`** button which automatically installs `usbipd`, enables persistent kernel modules, and configures `udev` hotplug auto-export.

### ● VPN
Scans your Virtual Private Networks (**Tailscale**, **ZeroTier**, and **WireGuard**), probes which peers have port `3240` active, and imports selected peers into the main server tree.
See [VPN_INTERNET_EN.md](VPN_INTERNET_EN.md) for complete configuration.

---

## 🌐 Connecting to Remote Server Platforms

USBAnywhere client connects transparently to any USB/IP host server:

### 🍎 Connecting to a macOS Server
1. On your Mac (Apple Silicon or Intel), run the 1-click installer:
   `ash
   curl -fsSL https://raw.githubusercontent.com/oscarlosu-lab/USBAnywhere-Server/main/scripts/install-server-mac.sh | sudo bash
   `
2. In USBAnywhere Client, enter the Mac's IP (e.g. 198.51.100.50) and click **📋 List**.
3. Select your joystick, SimRacing wheel, or controller and click **▶️ Connect**.
4. See [macOS Server Manual](https://github.com/oscarlosu-lab/USBAnywhere-Server/blob/main/docs/USAGE_MACOS_EN.md) for details.

### 🖥️ Connecting to a Windows Desktop Server
1. Run USBAnywhere-Server.exe on the host PC and click **📤 Share** on desired devices.
2. In USBAnywhere Client, click **🔍 Scan** to auto-discover it, or type its IP and click **📋 List**.
3. Select the device and click **▶️ Connect**.

### 🐧 Connecting to a Linux / Raspberry Pi Server
1. Use the **⚡ 1-Click Auto-Setup** button in the SSH wizard, or run install-server.sh on the host.
2. The server will appear automatically in the device tree with real-time latency measurement.
3. Keep it current with `sudo usbanywhere-ctl update` (Steam Controllers are released from `hid-steam` automatically before binding).

### 📱 Connecting to an Android Host Server
1. Open USBAnywhere Android app on your Android device / Android TV.
2. Enter the Android device IP in the client and click **📋 List** to attach controllers or DACs.

---

## Context Menu (Right Click)

```
┌───────────────────────────────────────────────┐
│ 🎮 1-1.2: DualSense Wireless Controller       │ ← Right-click here
└───────────────────────────────────────────────┘
                        │
                        ▼
            ┌───────────────────────────┐
            │ 🔗 Connect                │
            │ ❌ Disconnect             │
            ├───────────────────────────┤
            │ ⭐ Add to Favorites       │
            │ ❌ Remove from Favorites  │
            ├───────────────────────────┤
            │ 🗑️ Remove server          │
            │ 📋 Properties             │
            │ ✏️ Rename                 │
            │ 🏷️ Set USB Serial...      │
            │ 📌 Kernel Persistence(Boot)│
            │ 🛑 Stop Kernel Retries    │
            ├───────────────────────────┤
            │ ⚙️ Virtual Hub Ports...   │
            │ 🔧 Export Diagnostics...  │
            └───────────────────────────┘
```

| Option | Description |
|--------|-------------|
| 🔗 Connect | Connects the remote USB device (or favorite) to your PC |
| ❌ Disconnect | Releases the connected USB device |
| ⭐ Add to Favorites | Saves the device for quick reconnection (with `[Rev:XXXX]` hardware revision disambiguation) |
| ❌ Remove from Favorites | Removes the device from the favorites list |
| 🔍 Match by VID:PID | Enables automatic BusID remapping by hardware `VID:PID` when Android/hub ports change (`v4.0.0`, enabled by default) |
| 🎬 Attach Mode | Choose `always`, `only-during-stream` (auto-attach during active streaming), or `manual` (`v4.0.0`) |
| 🗑️ Remove server | Removes the server from the tree |
| 📋 Properties | Displays detailed info (`VID:PID`, manufacturer, product, local port) |
| ✏️ Rename | Assigns a persistent custom friendly name to the device (`VID:PID`) |
| 🏷️ Set USB Serial... | Assigns a custom USB serial string for stable COM/HID/dongle identity (`v4.0.0`) |
| 📌 Kernel Persistence (Boot) | Toggles `usbip2_ude` kernel-level persistent attach across Windows reboots (`v4.0.0`) |
| 🛑 Stop Kernel Retries | Cancels active kernel-level attach retry attempts (`v4.0.0`) |
| ⚙️ Virtual Hub Ports... | Configures the `usbip2_ude` Virtual Hub USB 2.0 / USB 3.0 port counts (`v4.0.0`) |
| 🔧 Export Diagnostics... | Generates a `.zip` diagnostics bundle with driver, port, hub, and log state (`v4.0.0`) |

## Shortcuts

- **Global Hotkey (`Ctrl+Alt+D`, configurable in `config.json`)** → Disconnect all attached USB/IP devices immediately (ideal for Moonlight / Sunshine / KVM switching)
- **Double-click** on device (in `USB Hubs` or `Favorites`) → Connect
- **Double-click** on connected device → Disconnect
- **Enter** in IP field → List devices

## Favorites & Performance Modes

Favorites are saved atomically in `config.json` and automatically reconnect (up to 3 attempts) if the network link drops briefly. With **Match by VID:PID** enabled (default), both auto-reconnect and manual favorite connections automatically remap to the device's new active BusID if a server (such as Android `usbfs` or a USB hub) re-enumerates it on a different port.

### ⚡ USB/IP Performance Modes (Status Bar Toggle)

You can switch the kernel driver receive mode at any time by clicking the **`[⚡ Mode: Zero-Copy]`** / **`[🏎️ Mode: Low-Latency]`** button in the bottom status bar:

| Mode | Best for | Technical Description |
|---|---|---|
| **⚡ Mode: Zero-Copy** *(Default)* | Storage disks, flash drives, HD webcams, SDR | Utilizes direct network buffers without intermediate kernel copies (`--receive-mode=zero-copy`), delivering maximum throughput. |
| **🏎️ Mode: Low-Latency** | Game controllers, SimRacing wheels, mice, keyboards, HID | Powered by Winsock Kernel (WSK) event callbacks (`--receive-mode=low-latency`) to minimize input lag on high-polling interactive peripherals. |

### 🔌 Clean Graceful Detach

When closing the application, shutting down Windows (`AutoDetachOnExit: true`), or uninstalling drivers, USBAnywhere gracefully detaches and releases all active USB ports before terminating. This prevents the remote Linux server from leaving ports in a locked (*busy*) state.

## 🖥️ System Tray & Headless Startup

- **☑️ Start minimized to tray**: Toggle in the bottom status panel (and in the tray menu) allowing the client to launch silently to the system tray without displaying a window on Windows startup, keeping your remote USB devices permanently connected.
- When **minimizing** (or launching with `--minimized` / `-m`), the app hides to the system tray.
- **Double-click** on the tray icon to restore the window at any time.
- **Right-click** for quick menu: `📡 Scan network`, `🔌 Disconnect all`, `☑️ Start minimized to tray`, `🔼 Show USBAnywhere`, `❌ Exit`.
- **Headless CLI Commands (Sunshine / Apollo / Moonlight Do & Undo):**
  - **Do (Attach):** `USBAnywhere.exe --minimized --connect <ip|hostname|mac> <busid|vid:pid>` (or `--attach`), e.g. `--connect usbip-host.local 045e:02fe` (resolves active remote BusID by `VID:PID` automatically).
  - **Undo (Detach):** `USBAnywhere.exe --disconnect-all` (or `--disconnect <port>` / `--quit`).
- **Android TV / Nvidia Shield USB Audio Note:** Grant the USB Host prompt on TV; deep sleep can power-cycle OTG ports (use Auto-Share or replug after wake), and rootless `usbfs` isochronous streaming may have bandwidth/HAL limits on high-rate UAC2 dongles.
- **Real-Time Kernel Push Events:** The Windows client listens directly to `usbip2_ude` state transitions over asynchronous `ReadFile` / `DeviceIoControl` so connected device status updates immediately without polling subprocesses.

## 🔧 Status Bar & Driver Lifecycle

```
╔══════════════════════════════════════════════════════════════════════════╗
║ ✓ Ready  [⚡ Mode: Zero-Copy]   Driver: Installed ✓ [Install][Uninstall] ║
╚══════════════════════════════════════════════════════════════════════════╝
```

- **Install**: Cleans up any stale virtual nodes and installs the Microsoft WHQL-certified drivers (`usbip2_filter.inf` and `usbip2_ude.inf`), instantiating the `ROOT\USBIP_WIN2\UDE` virtual host controller.
- **Uninstall**: Detaches active USB/IP devices first, removes the virtual UDE node, and safely removes DriverStore packages in two stages without disrupting physical USB 3.0 Root Hubs or third-party virtual adapters (such as Parsec).
- **Temporary driver** (checkbox, off by default): installs the drivers when USBAnywhere starts if none are present (`FALTANTE`) and, on exit, detaches all devices and uninstalls them. Pre-existing DriverStore packages are never removed, and ownership is persisted so a crash recovers on the next run.

## 🛡️ Kernel Boot Persistence, Custom Serials, Hub Ports & Diagnostics (`v4.0.0`)

- **Kernel Boot Persistence**: Save attached USB devices directly in the `usbip2_ude` kernel driver configuration so they automatically re-attach at Windows boot before user login.
- **Custom USB Serial Numbers**: Assign a custom `Serial` string per remote device (via Properties / Persistent config) to keep COM ports, game controllers, or licenses consistent across reconnections.
- **Virtual Hub Port Count**: Adjust the virtual USB 2.0 and USB 3.0 port capacity (`30` / `30` by default) from the status bar / kernel configuration dialog.
- **One-Click Diagnostics Bundle (`v4.0.0`)**: Click **`🔧 Export Log`** in the Activity Log header (or run `USBAnywhere.exe --export-diagnostics`) to save a `.zip` bundle containing driver status, imported VHCI ports, Virtual Hub configuration, UI activity, and both portable/installed `.log` files, reveal it in File Explorer, and optionally open GitHub Issues. On Linux/macOS, run `usbanywhere-ctl export-logs`.

## 🔐 Pairing, Pinned TLS 1.3, Streaming Handoff & Automation (`v4.0.0`)

- **6-Digit / `UA2:` Zero-Config Pairing & Pinned TLS 1.3 (`TCP 3243`)**: Click **🔐 Pair** (or run `USBAnywhere.exe --pair <host> <code>`) to pair with Windows, macOS, Linux, or Android hosts using single-use 6-digit codes or `UA2:` QR tokens. Once paired, `UsbipService` automatically establishes a certificate-pinned TLS 1.2/1.3 loopback bridge over `TCP 3243`.
- **Multi-Provider Streaming Handoff (`only-during-stream`)**: Detects **Sunshine, Apollo, Vibeshine, Vibepollo, Parsec, and Steam Remote Play** and automatically attaches/detaches favorites configured with `only-during-stream`. Outside a stream, these favorites are not reconnected in the background.
- **Windows Multi-Session Isolation**: Enforces WTS session ownership for attached ports and suppresses background auto-connects when your Windows session is locked or disconnected.
- **Local HTTP REST API (`127.0.0.1:13241`), 6-Tool MCP Server & Headless JSON CLI**: Enable the local API from the bottom status bar (`📋 Token` copies the Bearer token), run `usbanywhere-mcp.py` for AI/MCP clients, query `USBAnywhere.exe --status --json` / `--doctor --json` without UAC prompts, or integrate with Home Assistant via [HOME_ASSISTANT.md](HOME_ASSISTANT.md).
- **Custom USB/IP TCP Port (`host:port`)**: Enter `host:port` or `[ipv6]:port` (e.g., `usb-host.local:8000` or `198.51.100.10:8000`) in the client address bar, `--connect`, favorites, or Linux client while keeping control/discovery on port `3241`. On Linux servers run `usbanywhere-ctl policy port <port>` (and restart), on Windows Server set **USB/IP TCP port** in Settings (transparent forwarder to `127.0.0.1:3240`), and macOS/Android servers expose the port setting directly in Settings.

---

## 📚 More Information

- **[VR_FACIAL_TRACKER_GUIDE_EN.md](VR_FACIAL_TRACKER_GUIDE_EN.md)** - Optimization guide for VR Headsets, HTC Vive Facial Tracker & Webcams (VRChat / VRCFaceTracking)
- **[README.md](../README.md)** - Installation and main features
- **[RASPBERRY_PI_SERVER_EN.md](RASPBERRY_PI_SERVER_EN.md)** - Setup server on Raspberry Pi / Linux
- **[macOS Server Guide](https://github.com/oscarlosu-lab/USBAnywhere-Server/blob/main/docs/USAGE_MACOS_EN.md)** - Setup native server on Apple Mac (Apple Silicon & Intel)
- **[Windows ARM64 Guide](README_ARM64.md)** - Test-signing instructions for Snapdragon X Elite / Surface Pro
- **[VPN_INTERNET_EN.md](VPN_INTERNET_EN.md)** - Remote connection over Internet (Tailscale / ZeroTier / WireGuard)
- **[CHANGELOG.md](../CHANGELOG.md)** - Complete version history

## Linux Server Maintenance (`v4.0.0`)

- **One-command update**: `sudo usbanywhere-ctl update` checks GitHub for a newer server release, verifies the installer script and applies it after a `[y/N]` confirmation (`--check` only reports; `--force` reinstalls services and rules).
- **Arch / Manjaro**: The installer no longer performs partial upgrades (`pacman -Sy`); it uses a full upgrade (`pacman -Syu`) so system libraries are never left half-updated.
- **systemd**: The service unit recovers cleanly after restarts or crashes (`systemctl restart`).
- **Steam Controller / Valve dongles (`28de`)**: Before binding, the server releases the `hid-steam` driver interfaces and resets the device so it leaves *lizard mode* cleanly when attached on the client.

## Multi-User & Shared Teams

For shared offices or lab setups (such as USB license dongles shared across workstations):

- **Strict Shared-Only mode**: enable **Only expose explicitly shared devices** in the Windows Server **Settings** window, or run `usbanywhere-ctl policy only-shared on` on Linux (`off` to restore on-demand binding). When enabled, remote clients only see explicitly shared devices and on-demand `BIND` requests for unshared ports are rejected.
- **Server-side nicknames**: right-click a device in the Windows Server list → **Set Nickname...**, or run `usbanywhere-ctl policy nickname <vid:pid:serial|bus:busid|vid:pid> "<Label>"` on Linux (`--clear` to remove). Nicknames are keyed by `VID:PID:Serial` when a real USB serial is available (falling back to `bus:<busid>` / `VID:PID`) and advertised automatically to every client.
- **Occupant visibility & Request Release**: devices currently attached by another workstation display a lock icon with the holder name and elapsed duration. Right-click → **Request Release** (or click **Connect** and confirm) to queue a release prompt on the holder's client so they can disconnect and hand over the device with one click.

## 📸 Screenshots (v4.0.0)

| Windows Client (Dark) | Windows Client (Light) |
|---|---|
| ![USBAnywhere v4.0.1 Windows Dark](assets/captures/capture_01_mainwindow_dark.png) | ![USBAnywhere v4.0.1 Windows Light](assets/captures/capture_04_mainwindow_light.png) |

| mTLS 1.3 Mutual Pairing (Port 3243) | Linux Desktop GUI (Avalonia) |
|---|---|
| ![USBAnywhere v4.0.0 mTLS Pairing](assets/captures/capture_05_mtls_pairing.png) | ![USBAnywhere v4.0.0 Linux GUI](assets/captures/capture_06_linux_gui.png) |

| SSH Linux / Raspberry Pi Wizard | VPN Peer Discovery (Tailscale / ZeroTier) |
|---|---|
| ![USBAnywhere v4.0.0 SSH Setup](assets/captures/capture_02_ssh_dialog.png) | ![USBAnywhere v4.0.0 VPN Peers](assets/captures/capture_03_vpn_dialog.png) |

> **Key highlights in v4.0.0**: Mutual TLS 1.3/1.2 pairing, unified Linux desktop GUI (Avalonia), native WHQL `usbip2_ude` drivers, 15 languages with 1-click EN↔System switch, and 1-click redacted diagnostics.

