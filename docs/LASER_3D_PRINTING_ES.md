# 🔥 Cortadores Láser (LightBurn / GRBL / Ruida) e 🖨️ Impresoras 3D por USB/IP

🌐 **Idioma / Language:** [English](LASER_3D_PRINTING_EN.md) | **Español**

**USBAnywhere** te permite dejar tu **grabador láser de diodo/CO2** y tus **impresoras 3D** en un garaje o taller ventilado conectados a una Raspberry Pi, Orange Pi o mini PC, mientras trabajas desde **LightBurn**, **LaserGRBL**, **PrusaSlicer**, **OrcaSlicer** o **Cura** en Windows 10/11 por Wi-Fi, Ethernet o VPN (Tailscale).

[![Ko-fi](https://img.shields.io/badge/Ko--fi-Apoyar%20Proyecto-FF5E5B?style=flat-square&logo=ko-fi&logoColor=white)](https://ko-fi.com/oscarlosu)

---

## 🎯 Por Qué los Makers Chocan con el Límite Gratuito de VirtualHere

En un taller real conectas **2 a 4 dispositivos USB a la vez** en la misma Raspberry Pi:
1. **Controladora Láser** (`CH340`, `CP2102`, `FT232R` o `USB CDC-ACM`)
2. **Cámara Cenital de Alineación LightBurn** (cámara UVC)
3. **Eje Rotatorio / Segunda Cámara / Lector USB**
4. **Placa de Impresora 3D** (`Marlin`, `Klipper`, `Prusa`, `Creality`, `Anycubic`, `Elegoo`)

La edición gratuita de VirtualHere permite **1 solo dispositivo** (para múltiples dispositivos requiere licencia de **$49+ por servidor**). **USBAnywhere es 100% gratuito y Open Source (GPL-3.0) sin límite de dispositivos simultáneos.**

---

## 🧩 Hardware Soportado y Puentes USB-Serie

| Categoría | Software y Hardware Probado | Chipset / Protocolo | Modo Recomendado |
|---|---|---|---|
| **Láser de Diodo** | xTool, Sculpfun, Ortur, Atomstack, Creality Falcon, TwoTrees | `CH340/CH341`, `CP2102`, `FT232R`, `USB CDC-ACM` | `Low-Latency` |
| **Láser CO2 / DSP** | Ruida, Trocen, OMTech (`LightBurn` DSP) | `FTDI FT245R / FT232R` | `Low-Latency` |
| **Cámaras Cenitales** | Cámaras UVC LightBurn 5MP / 8MP / 4K | `UVC Video` (Isócrono / Bulk) | `Zero-Copy` |
| **Impresoras 3D** | Prusa, Creality, Anycubic, Elegoo, Voron (Marlin / Klipper) | `CH340`, `CP2102`, `STM32 CDC`, `ADXL345` | `Low-Latency` |

---

## 🚀 Instalación del Taller en 3 Pasos

### Paso 1 — Desplegar el Servidor Linux / Raspberry Pi (1 Comando)
Conecta el láser, la cámara cenital y la impresora 3D a tu Raspberry Pi / Linux y ejecuta:
```bash
curl -fsSL https://raw.githubusercontent.com/oscarlosu-lab/USBAnywhere/main/scripts/install-server.sh | sudo bash
```
Para actualizar un servidor ya instalado conservando `/etc/usbanywhere`:
```bash
usbanywhere-ctl update --check
sudo usbanywhere-ctl update
```

### Paso 2 — Conectar desde el Cliente Windows (`v3.6.6+`)
1. Abre **USBAnywhere** (`USBAnywhere.exe`) en tu PC Windows.
2. Pulsa **`🔍 Escanear`** (o introduce la IP de tu Raspberry Pi, ej. `198.51.100.50`, o tu IP de Tailscale).
3. Haz doble clic en el **puerto serie del láser** (`CH340` / `CP2102` / `FTDI`) y en la **cámara UVC cenital**.
4. Ambos aparecerán de forma nativa en el **Administrador de Dispositivos de Windows** (`COMx` y Cámara local).

### Paso 3 — Abrir LightBurn / Slicer
- **LightBurn**: Selecciona tu puerto `COMx` y tu cámara cenital exactamente igual que si estuvieran conectados por cable USB directo al portátil.
- **PrusaSlicer / Cura / Klipper**: Flashea firmware o envía G-code al puerto serie virtualizado.

---

## 🛡️ Checklist Anti-Cortes en Grabados Largos

1. **Usa `Low-Latency` para Serie/GRBL** y **`Zero-Copy` para Cámaras UVC de alta resolución** (configurable por dispositivo en Favoritos).
2. **Autosuspend USB Desactivado Automáticamente**: `usbanywhere-ctl` desactiva el ahorro de energía USB en Linux al compartir un dispositivo.
3. **Prioriza Cable Ethernet o Wi-Fi 5 GHz** entre el taller y el router para grabados largos o vídeo 4K.
4. **Raspberry Pi con Hubs USB**: Ejecuta `usbanywhere-ctl doctor` para comprobar `dtoverlay=dwc2,dr_mode=host`.

---

## 🎬 Vídeo Tutoriales
- ▶️ **[Ver Tutorial de Láser y Cámara LightBurn (ES)](https://www.youtube.com/watch?v=xz9jhgLx3pc)**
- ▶️ **[Watch Diode Laser & LightBurn Camera Tutorial (EN)](https://www.youtube.com/watch?v=lyqBBE8xdFQ)**
