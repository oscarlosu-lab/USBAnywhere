# 🍓 USB/IP Server on Raspberry Pi

🌐 **Language / Idioma:** **English** | [Español](RASPBERRY_PI_SERVER_ES.md)

Step-by-step guide to configure a USB/IP server on Raspberry Pi OS.

## 📋 Requirements

- Raspberry Pi (any model with USB)
- Raspberry Pi OS (Debian-based)
- Local network connection
- USB device to share

## ⚡ Option A: 1-Line Plug & Play Installer (Recommended)

Run this single command on your Raspberry Pi to automatically install `usbip`, configure the `systemd` daemon, and enable **`udev` hotplug auto-export** (so any USB device you plug into the Pi is shared automatically like VirtualHere):

```bash
curl -fsSL https://raw.githubusercontent.com/oscarlosu-lab/USBAnywhere-Server/main/scripts/install-server-linux.sh | sudo bash
```

---

## 🚀 Option B: Manual Installation

```bash
# 1. Update system
sudo apt update && sudo apt upgrade -y

# 2. Install USB/IP
sudo apt install -y linux-tools-generic

# 3. Load kernel module
sudo modprobe usbip_host

# 4. Start daemon
sudo usbipd -D
```

## 📱 Share a USB Device

### Step 1: View available devices
```bash
sudo usbip list -l
```

Example output:
```
 - busid 1-1.4 (0bda:8152)
   Realtek Semiconductor Corp. : RTL8152 Fast Ethernet Adapter
```

### Step 2: Share device (bind)
```bash
sudo usbip bind -b 1-1.4
```

### Step 3: Verify it's shared
```bash
sudo usbip list -l
```
Should show `(attached)` next to the device.

## 🔄 Make Persistent (Autostart)

### Option 1: 1-Click Auto-Installer (Recommended)
If you used the 1-Click Installer (`install-server.sh`), `usbipd.service` and `usbanywhere-autounbind.service` (On-Demand Dynamic Binding on TCP `3241`) are **already installed and enabled automatically**.

### Option 2: Create manual systemd service

```bash
sudo nano /etc/systemd/system/usbipd.service
```

Content:
```ini
[Unit]
Description=USB/IP Daemon
After=network.target

[Service]
Type=forking
ExecStart=/usr/sbin/usbipd -D
ExecStartPost=/bin/sleep 1
ExecStartPost=/usr/sbin/usbip bind -b 1-1.4
Restart=on-failure

[Install]
WantedBy=multi-user.target
```

Enable:
```bash
sudo systemctl daemon-reload
sudo systemctl enable usbipd
sudo systemctl start usbipd
```

### Option 2: Add to rc.local

```bash
sudo nano /etc/rc.local
```

Add before `exit 0`:
```bash
modprobe usbip_host
usbipd -D
sleep 2
usbip bind -b 1-1.4
```

## ⚠️ Troubleshooting

### "usbip: command not found"
```bash
sudo apt install linux-tools-$(uname -r)
# Or if that doesn't work:
sudo apt install linux-tools-generic
```

### "Cannot find device"
```bash
# See all connected USB
lsusb
# See details
sudo usbip list -l
```

### "Device busy"
```bash
# Unmount if mounted
sudo umount /dev/sdX
# Then bind
sudo usbip bind -b 1-1.4
```

### "Connection refused" from Windows
```bash
# Verify daemon is running (usbanywhere if 1-click installer, or usbipd if manual)
sudo systemctl status usbanywhere 2>/dev/null || sudo systemctl status usbipd
# Or verify process
ps aux | grep -E 'usbipd|usbanywhere'
```

## 🔌 Unshare Device

```bash
sudo usbip unbind -b 1-1.4
```

## 📊 View Status

```bash
# Shared devices
sudo usbip list -l

# Active connections
sudo usbip port

# Logs (use usbanywhere for 1-click installer, or usbipd for manual service)
journalctl -u usbanywhere -u usbipd -f
```

## 🔥 Firewall

If you have an active firewall (ufw), restrict port 3240 to your local subnet (recommended):
```bash
# Allow only from your local network (e.g., 198.51.100.0/24)
sudo ufw allow from 198.51.100.0/24 to any port 3240 proto tcp comment 'USBAnywhere LAN'

# Or open port 3240 globally if on an isolated/dedicated LAN:
# sudo ufw allow 3240/tcp
```

---

---

## 🎮 DualSense & Composite Audio Controllers (Preventing Kernel Oops)

The Sony **DualSense** (`054c:0ce6`), **DualSense Edge** (`054c:0df2`), and similar composite gamepads bundle both a standard HID gamepad interface (buttons, triggers, sticks, touchpad, motion gyro, rumble) and isochronous USB Audio interfaces (mic and headset).

On low-power ARM boards (e.g. Raspberry Pi Zero 2 W) running Linux kernel 6.x, streaming or alternating settings on isochronous audio endpoints over USB/IP can trigger a kernel Oops (`stub_send_ret_submit` dereference in `usbip_host`).

USBAnywhere automatically installs the audio isolation rule during `install-server-linux.sh`. You can also manage it anytime via:

```bash
# Enable mitigation (keeps Gamepad HID active, de-authorizes audio endpoints)
sudo usbanywhere-ctl fix-dualsense enable

# Check status
usbanywhere-ctl fix-dualsense status

# Disable mitigation
sudo usbanywhere-ctl fix-dualsense disable
```

Or manually install the persistent udev rule:

```bash
sudo bash -c 'cat << "EOF" > /etc/udev/rules.d/99-usbanywhere-dualsense-fix.rules
# Disable DualSense audio interfaces to prevent usbip_host isochronous Oops
ACTION=="add", SUBSYSTEM=="usb", ENV{DEVTYPE}=="usb_interface", ATTRS{idVendor}=="054c", ATTR{bInterfaceClass}=="01", ATTR{authorized}="0"
EOF'

sudo udevadm control --reload-rules && sudo udevadm trigger
```

## 🔒 Control API Security (`allowed_ips` & `control_token`) & UAS Storage Notice

Restrict access to the TCP `3241` control plane on Linux hosts using `usbanywhere-ctl`:

```bash
sudo usbanywhere-ctl policy allow-ip 198.51.100.50
sudo usbanywhere-ctl policy deny-ip 198.51.100.50
sudo usbanywhere-ctl policy set-token <secret-token>
sudo usbanywhere-ctl policy clear-token
sudo usbanywhere-ctl policy show
```

- **UAS External SSDs**: External drives using the `uas` (USB Attached SCSI) driver trigger a compatibility warning before binding; standard `usb-storage` mode is recommended if a drive fails to enumerate remotely.

## 🔐 Pairing, TLS 1.3, `bind_address` & MCP (`v3.6.0`)

```bash
# Generate single-use 6-digit / UA2: pairing token (syncs with dynamic-daemon)
sudo usbanywhere-ctl pair --json

# Manage TLS 1.3 tunnel (port 3243) and diagnostics
sudo usbanywhere-ctl tls-tunnel status
usbanywhere-ctl status --json
usbanywhere-ctl doctor --json
usbanywhere-ctl logs          # last 100 lines (non-blocking); pass -f to follow
```

- **Scoped `bind_address`**: Set `bind_address` in `/etc/usbanywhere/policy.json` to bind `usbipd` (via systemd drop-in), `TCP 3241`, and `TLS 3243` exclusively to your LAN or VPN interface.
- **`PAIR_CREATE` Loopback Guard**: Remote `PAIR_CREATE` requests on `TCP 3241` are restricted to loopback unless `control_token` is configured.
- **6-Tool MCP Server**: Run `python3 /usr/local/bin/usbanywhere-mcp.py` (or from `scripts/usbanywhere-mcp.py`) for stdio JSON-RPC 2.0 automation.

## 🔄 Updating the Linux / Raspberry Pi Server

Update `usbanywhere-ctl`, systemd services, and udev rules cleanly (while preserving `/etc/usbanywhere/policy.json`):

```bash
# Check whether a newer version is available
usbanywhere-ctl update --check

# Download, syntax-verify, and apply the server update
sudo usbanywhere-ctl update

# Force reinstall even if already on the latest version
sudo usbanywhere-ctl update --force
```

You can also trigger this from the interactive TUI (`usbanywhere-ctl`) by pressing `[u]`. If you are updating from an older release that predates the `update` subcommand, re-run the 1-line installer above.

## 📝 Notes

- The `bus-id` (e.g., `1-1.4`) may change if you reconnect the device
- Some USB devices are not compatible with USB/IP
- **Logitech Unifying Receivers (`046d:c52b`, `046d:c532`, K400 / K400 Plus)**: Starting in Windows client `v3.6.6`, the client automatically switches the receiver out of Linux `hid-logitech-dj` mode to standard HID upon attach, so you do **not** need to blacklist `hid_logitech_dj` on the Raspberry Pi.
- The server must be on the same network as the Windows client
