# 🔥 Laser Cutters (LightBurn / GRBL / Ruida) & 🖨️ 3D Printers Over USB/IP

🌐 **Language / Idioma:** **English** | [Español](LASER_3D_PRINTING_ES.md)

**USBAnywhere** lets you keep your **diode/CO2 laser engraver** and **3D printers** in a ventilated garage or workshop connected to a quiet Raspberry Pi, Orange Pi, or mini PC, while running **LightBurn**, **LaserGRBL**, **PrusaSlicer**, **OrcaSlicer**, or **Cura** directly from your Windows 10/11 workstation over Wi-Fi, Ethernet, or Tailscale VPN.

[![Ko-fi](https://img.shields.io/badge/Ko--fi-Support%20Project-FF5E5B?style=flat-square&logo=ko-fi&logoColor=white)](https://ko-fi.com/oscarlosu)

---

## 🎯 Why Makers Hit VirtualHere's Free Limit

A typical laser or 3D-printing bench plugs **2 to 4 USB peripherals** into the same Raspberry Pi at once:
1. **Laser Controller** (`CH340`, `CP2102`, `FT232R`, or `CDC-ACM`)
2. **Overhead LightBurn Alignment Camera** (UVC webcam)
3. **Rotary Axis / Secondary Camera / USB Drive**
4. **3D Printer Mainboard** (`Marlin`, `Klipper`, `Prusa`, `Creality`, `Anycubic`, `Elegoo`)

VirtualHere's free tier is limited to **1 device** (unlocking multiple devices requires a **$49+ license per server**). **USBAnywhere is 100% free & open source (GPL-3.0) with unlimited simultaneous USB devices.**

---

## 🧩 Supported Hardware & USB-Serial Bridges

| Category | Tested Software & Hardware | USB Bridge / Protocol | Recommended Mode |
|---|---|---|---|
| **Diode Lasers** | xTool, Sculpfun, Ortur, Atomstack, Creality Falcon, TwoTrees | `CH340/CH341`, `CP2102`, `FT232R`, `USB CDC-ACM` | `Low-Latency` |
| **CO2 / DSP Lasers** | Ruida, Trocen, OMTech (`LightBurn` DSP) | `FTDI FT245R / FT232R` | `Low-Latency` |
| **Overhead Cameras** | LightBurn 5MP/8MP/4K UVC alignment cameras | `UVC Video` (Isochronous/Bulk) | `Zero-Copy` |
| **3D Printers** | Prusa, Creality, Anycubic, Elegoo, Voron (Marlin / Klipper) | `CH340`, `CP2102`, `STM32 CDC`, `ADXL345` | `Low-Latency` |

---

## 🚀 3-Step Wireless Workshop Setup

### Step 1 — Bootstrap the Linux / Raspberry Pi Server (1 Command)
Plug your laser, overhead camera, and 3D printer into your Raspberry Pi / Linux host and run:
```bash
curl -fsSL https://raw.githubusercontent.com/oscarlosu-lab/USBAnywhere/main/scripts/install-server.sh | sudo bash
```
To update an existing Linux server anytime while preserving `/etc/usbanywhere`:
```bash
usbanywhere-ctl update --check
sudo usbanywhere-ctl update
```

### Step 2 — Connect From Windows Client (`v3.6.6+`)
1. Open **USBAnywhere** (`USBAnywhere.exe`) on your Windows PC.
2. Click **`🔍 Scan`** (or enter your Raspberry Pi IP, e.g. `198.51.100.50`, or Tailscale IP).
3. Double-click your **Laser Serial Port** (`CH340` / `CP2102` / `FTDI`) and your **Overhead UVC Camera**.
4. Both appear natively in **Windows Device Manager** as a local COM port (`COMx`) and local camera.

### Step 3 — Open LightBurn / Slicer
- **LightBurn**: Select your laser's `COMx` port and overhead camera directly as if plugged into your laptop.
- **PrusaSlicer / Cura / OctoPrint / Klipper**: Flash firmware or stream G-code straight to the virtualized COM port.

---

## 🛡️ Zero Mid-Burn Disconnect Checklist

1. **Use `Low-Latency` for Serial/GRBL** and **`Zero-Copy` for High-Res Overhead Cameras** (set per-device in Favorite profiles).
2. **USB Autosuspend Disabled Automatically**: `usbanywhere-ctl` disables Linux USB autosuspend on shared devices so long engraving jobs don't drop.
3. **Prefer Ethernet or 5 GHz Wi-Fi** between the workshop Pi and router for multi-hour burns or 4K camera feeds.
4. **Raspberry Pi 4 / Pi Zero 2 W Hub HATs**: Run `usbanywhere-ctl doctor` to verify `dtoverlay=dwc2,dr_mode=host` if using external USB 2.0 hubs.

---

## 🎬 Video Tutorial
- ▶️ **[Watch Diode Laser & LightBurn Camera Tutorial (EN)](https://www.youtube.com/watch?v=lyqBBE8xdFQ)**
- ▶️ **[Ver Tutorial de Láser y Cámara LightBurn (ES)](https://www.youtube.com/watch?v=xz9jhgLx3pc)**
