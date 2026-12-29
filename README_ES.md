# 🌐 USBAnywhere — La Alternativa Libre y Gratuita a VirtualHere para Windows

🌐 **Idioma / Language:** [English](README.md) | **Español**

**v4.0.0** | [🌍 Web Oficial](https://oscarlosu-lab.github.io/USBAnywhere/) | [📦 Releases y Descargas](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest) | [🌐 USBAnywhere Server (Windows y macOS)](https://github.com/oscarlosu-lab/USBAnywhere-Server) | [📱 USBAnywhere Android](https://github.com/oscarlosu-lab/USBAnywhere-Android) | [💬 Comunidad Reddit](https://www.reddit.com/r/UsbAnywhere/) | [📖 Manual de Usuario](docs/USAGE_ES.md) | [🌐 Conexión VPN](docs/VPN_INTERNET_ES.md)

> [!CAUTION]
> **Aviso de Seguridad — Solo Descargas Oficiales:** Las versiones oficiales se distribuyen **exclusivamente** a través de [oscarlosu-lab/USBAnywhere/releases](https://github.com/oscarlosu-lab/USBAnywhere/releases), [oscarlosu-lab/USBAnywhere-Server/releases](https://github.com/oscarlosu-lab/USBAnywhere-Server/releases), [oscarlosu-lab/USBAnywhere-Android/releases](https://github.com/oscarlosu-lab/USBAnywhere-Android/releases), [oscarlosu-lab/USBAnywhere-Downloads](https://github.com/oscarlosu-lab/USBAnywhere-Downloads) y [oscarlosu-lab/SnakeUSBIP/releases](https://github.com/oscarlosu-lab/SnakeUSBIP/releases). **No** descargues archivos desde espejos de terceros ni clones de suplantación (como `kingakov2908/USBAnywhere`, `kingakov2908.github.io`, `Sabinsuborderhyperoartia354/USBAnywhere-Android` o `sabinsuborderhyperoartia354.github.io`). Verifica siempre las sumas SHA-256.

> **¿Por qué conformarte con 1 dispositivo en la edición gratuita o pagar 49,00 $ por servidor?**
> **USBAnywhere** conecta **ilimitados** periféricos USB remotos por LAN, Wi-Fi e Internet con **cero licencias**, **drivers certificados WHQL por Microsoft** y **latencia ultrabaja ajustable**.

Transforma cualquier dispositivo Linux (o PC Windows) en un Hub USB Virtual de alto rendimiento accesible desde Windows 10 y 11. Compatible con **Raspberry Pi, Orange Pi, Banana Pi, Proxmox/HomeLab, Steam Deck, routers OpenWRT, CrealityBox** y cualquier servidor ARM/x86 con Linux.

[![CI Build & Tests](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/ci.yml)
[![CodeQL SAST](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/codeql.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/codeql.yml)
[![Gitleaks Secret Scan](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/security.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/security.yml)
[![SignPath Release Signing](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/sign-release.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/sign-release.yml)
[![GitHub Pages](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/pages.yml/badge.svg?branch=main)](https://github.com/oscarlosu-lab/USBAnywhere/actions/workflows/pages.yml)
[![Latest Release](https://img.shields.io/github/v/release/oscarlosu-lab/USBAnywhere?style=flat-square&logo=github&color=0ea5e9)](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest)
[![GitHub Downloads](https://img.shields.io/github/downloads/oscarlosu-lab/USBAnywhere/total?style=flat-square&logo=github&color=blue&label=Descargas%20Cliente)](https://github.com/oscarlosu-lab/USBAnywhere/releases)
[![Mirror Downloads](https://img.shields.io/github/downloads/oscarlosu-lab/USBAnywhere-Downloads/total?style=flat-square&logo=github&color=0ea5e9&label=Descargas%20Mirror)](https://github.com/oscarlosu-lab/USBAnywhere-Downloads/releases)
[![Last Commit](https://img.shields.io/github/last-commit/oscarlosu-lab/USBAnywhere?style=flat-square&color=10b981)](https://github.com/oscarlosu-lab/USBAnywhere/commits/main)
[![Issues Closed](https://img.shields.io/github/issues-closed/oscarlosu-lab/USBAnywhere?style=flat-square&color=22c55e)](https://github.com/oscarlosu-lab/USBAnywhere/issues?q=is%3Aissue+is%3Aclosed)
[![Security Policy](https://img.shields.io/badge/Security-Policy%20%26%20Zero--Trust-10b981?style=flat-square&logo=shield&logoColor=white)](SECURITY.md)
[![Code Signing](https://img.shields.io/badge/Code%20Signing-SignPath%20Foundation-6366f1?style=flat-square&logo=letsencrypt&logoColor=white)](CODE_SIGNING_POLICY.md)
[![Microsoft WHQL](https://img.shields.io/badge/Drivers-Microsoft%20WHQL%20%7C%20HVCI-0078D6?style=flat-square&logo=windows&logoColor=white)](https://github.com/oscarlosu-lab/USBAnywhere)
[![SHA-256 Verified](https://img.shields.io/badge/Checksums-SHA--256%20Verified-14b8a6?style=flat-square)](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest)
[![GitHub Stars](https://img.shields.io/github/stars/oscarlosu-lab/USBAnywhere?style=flat-square&logo=github&color=yellow)](https://github.com/oscarlosu-lab/USBAnywhere/stargazers)
[![Licencia](https://img.shields.io/badge/Licencia-GPLv3-blue.svg?style=flat-square)](https://www.gnu.org/licenses/gpl-3.0)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20(x64%20%26%20ARM64)-lightgrey?style=flat-square&logo=windows)](https://github.com/oscarlosu-lab/USBAnywhere)
[![Comunidad Reddit](https://img.shields.io/badge/Reddit-r%2FUsbAnywhere-FF4500?style=flat-square&logo=reddit&logoColor=white)](https://www.reddit.com/r/UsbAnywhere/)
[![Ko-fi](https://img.shields.io/badge/Ko--fi-Apoyar%20Proyecto-FF5E5B?style=flat-square&logo=ko-fi&logoColor=white)](https://ko-fi.com/oscarlosu)

---

## 🎥 Demo Real en 60s (LightBurn Pro + Láser GRBL + Cámara USB 5MP)

<a href="https://youtu.be/byy_o7lmflQ">
  <img src="https://img.youtube.com/vi/byy_o7lmflQ/maxresdefault.jpg" width="78%" alt="Demo real en directo: USBAnywhere v3.6.6 con LightBurn Pro, láser GRBL y cámara USB 5MP por LAN">
</a>

▶️ **[Ver Demo Real en Directo en YouTube (`youtu.be/byy_o7lmflQ`)](https://youtu.be/byy_o7lmflQ)** — captura real de `USBAnywhere v3.6.6` conectando un láser diodo GRBL CH340 (`COM6`) y una cámara UVC 5MP (`2592x1944 @ 15 fps`) desde una Raspberry Pi por LAN en `LightBurn Pro 2.1.04`.

### 📦 Gestores de Paquetes
- **Scoop (Windows Portable):** [`packaging/scoop/usbanywhere.json`](packaging/scoop/usbanywhere.json)
- **Arch Linux (AUR):** [`packaging/aur/PKGBUILD`](packaging/aur/PKGBUILD)
- **WinGet (`microsoft/winget-pkgs`):** Manifiesto enviado para `OscarLosu.USBAnywhere` (`v3.6.6`)

---

## 📦 ¿Qué repositorio necesito?

| Repositorio | Rol | Dónde se instala |
| :--- | :--- | :--- |
| **[USBAnywhere](https://github.com/oscarlosu-lab/USBAnywhere)** *(este repo)* | **Cliente** (Windows WPF + drivers WHQL y CLI Linux) + instalador de servidor Linux/Raspberry Pi (`scripts/install-server.sh`) | En el **PC que va a usar el dispositivo USB remoto** (y servidores Linux/Pi) |
| **[USBAnywhere-Server](https://github.com/oscarlosu-lab/USBAnywhere-Server)** | **Servidor Windows y macOS** (GUI/bandeja para compartir dispositivos USB locales) | Solo en el **PC Windows/Mac donde está enchufado el USB** |
| **[USBAnywhere-Android](https://github.com/oscarlosu-lab/USBAnywhere-Android)** | **Cliente y Host OTG sin root** para Android y Android TV | En móviles, tablets, Nvidia Shield o Meta Quest |
| **[SnakeUSBIP](https://github.com/oscarlosu-lab/SnakeUSBIP)** | **Edición de pruebas / staging** *(en migración hacia USBAnywhere)* | Rama experimental donde se prueban mejoras antes de su validación final; **USBAnywhere** es el producto final recomendado |

---

## ⚔️ ¿Por qué cambiar de VirtualHere a USBAnywhere?

| Característica | **USBAnywhere v4.0.0** | **VirtualHere** | **FlexiHub** | **USB Network Gate** |
| :--- | :---: | :---: | :---: | :---: |
| **Precio y Licencia** | **100% Gratis y Código Abierto (GPLv3)** | Gratis (1 disp.) · 49+ USD / Serv. | ~15–30+ USD / mes SaaS | +159,00 USD |
| **Dispositivos Simultáneos (Free)** | **♾️ Ilimitados** | ⚠️ Solo 1 (Edición gratuita) | ❌ Trial 20 min / 1 Conex. | ❌ Trial limitado |
| **Privacidad y Cero Cuentas** | **✅ 100% Local / Sin Cuentas Cloud** | ✅ Licencia Local | ❌ Cuenta Cloud Obligatoria | ✅ Licencia Offline |
| **Instalación Servidor en 1-Click** | ✅ **Auto-Instalador SSH y `udev` Hotplug** | ❌ Manual por consola | ⚠️ Demonio Cerrado | ❌ Demonio privativo |
| **Comunicación Kernel Windows** | ✅ **IOCTL Nativo VHCI + Eventos Push** | ✅ Driver Nativo | ✅ Servicio Privativo | ✅ Servicio Privativo |
| **Modos de Latencia de Red** | ✅ **Dual: Low-Latency WSK y Zero-Copy** | ⚙️ Genérico | ⚙️ Relay Privativo | ⚙️ Genérico |
| **Atajo Global y CLI Headless** | ✅ **`Ctrl+Alt+D` + `--disconnect-all`/`--quit`** | ❌ Solo GUI / Básico | ❌ GUI Cerrada | ⚠️ SDK de Pago |
| **Interfaz de Usuario** | ✅ **WPF Moderna (Temas Oscuro/Claro + Ping `[ms]`)** | 🕰️ Árbol clásico Win98 | 💻 App con Login | 💻 Pesada |
| **Drivers (Windows 10/11)** | ✅ **Certificados WHQL (Soporte HVCI)** | ✅ Firmados | ✅ Firmados | ✅ Firmados |
| **Integración VPN Nativa** | ✅ **Detección Tailscale, ZeroTier y WireGuard** | 💰 Extra / Manual | ⚠️ Servidores Relay Cloud | ❌ Manual |

---

## 🎯 Diseñado para las Comunidades cansadas de Muros de Pago

1. 🔥 **Cortadores y Grabadores Láser (LightBurn, GRBL, Ruida + Cámara Cenital)**
   Comparte tu láser de diodo o CO2 (`CH340`, `CP2102`, `FT232R`, xTool, Sculpfun, Ortur, Creality Falcon, OMTech) junto con tu cámara cenital por Wi-Fi o VPN sin cortes a mitad de grabado. 👉 **[Leer la Guía de Láser e Impresión 3D](docs/LASER_3D_PRINTING_ES.md)** ([Guía Web](https://oscarlosu-lab.github.io/USBAnywhere/laser-3d-printing.html)).
2. 🖨️ **Impresión 3D (Klipper, Marlin, Prusa, Creality, OctoPrint, OrcaSlicer / Cura)**
   Comparte múltiples cámaras USB, acelerómetros ADXL345 y placas de impresoras 3D sin cables.
3. 🎮 **Cloud Gaming, Moonlight / Sunshine y Steam Deck**
   Conecta mandos Xbox/DualSense (con vibración completa, gatillos adaptativos y audio), dongles de auriculares inalámbricos y teclados desde la Raspberry Pi de tu salón directamente a tu PC Gaming.
4. 🏎️ **SimRacing y Simuladores de Vuelo (HOTAS / VR)**
   Conecta volante, pedalera, caja de cambios, botonera y trackers VR simultáneamente por Ethernet usando el modo **Low-Latency WSK** sin pagar licencias por superar 1 dispositivo.
5. 🖥️ **HomeLab, Proxmox y Self-Hosted**
   Pasa coordinadores Zigbee/Z-Wave, llaves de seguridad física y dongles de licencia (AutoCAD, iLok, eToken) por LAN o VPN Tailscale.
6. 🥽 **Realidad Virtual y Seguimiento Facial (HTC Vive Facial Tracker, VRChat, Quest)**
   Transmite streams duales de cámaras infrarrojas a 60 FPS sin comprimir hacia VRCFaceTracking (VRCFT) usando el modo **Zero-Copy** y arranque minimizado en bandeja sin los congelamientos ni cortes habituales de VirtualHere. 👉 **[Leer la Guía de Optimización para VR y Facial Tracker](docs/VR_FACIAL_TRACKER_GUIDE_ES.md)**.

---

## 🎬 Vídeos Tutoriales y Guías (YouTube)

### ⚡ Demo Real en 60s: Láser GRBL y Cámara USB 5MP sin Cables en LightBurn
<a href="https://youtu.be/byy_o7lmflQ">
  <img src="https://img.youtube.com/vi/byy_o7lmflQ/maxresdefault.jpg" width="70%" alt="Láser GRBL y Cámara USB 5MP en LightBurn sin Cables — USBAnywhere">
</a>

▶️ **[Ver Demo Real en Directo en YouTube](https://youtu.be/byy_o7lmflQ)**

### 🌟 Masterclass Completa (La Alternativa GRATIS a VirtualHere)
<a href="https://www.youtube.com/watch?v=gKoUBd5_lj8">
  <img src="https://img.youtube.com/vi/gKoUBd5_lj8/maxresdefault.jpg" width="70%" alt="USBAnywhere: Tutorial Completo Alternativa a VirtualHere">
</a>

▶️ **[Ver Masterclass Completa en YouTube](https://www.youtube.com/watch?v=gKoUBd5_lj8)**

### 🔥 Tutorial Especializado: Láser Diodo y Cámara en LightBurn
Conecta tu grabadora láser diodo (GRBL/Ruida) y tu cámara cenital simultáneamente por Wi-Fi o VPN sin desconexiones ni límites de dispositivos:

<a href="https://www.youtube.com/watch?v=xz9jhgLx3pc">
  <img src="https://img.youtube.com/vi/xz9jhgLx3pc/maxresdefault.jpg" width="70%" alt="Conecta tu Láser Diodo y Cámara a LightBurn sin Cables">
</a>

▶️ **[Ver Tutorial de Láser y Cámara LightBurn en YouTube](https://www.youtube.com/watch?v=xz9jhgLx3pc)**

---

## 🆕 Novedades en v4.0.0

- 👥 **Multiusuario y Equipos Compartidos (`#44`)**: Apodos de dispositivo en servidor, modo estricto *Solo compartidos*, seguimiento de ocupante con ventana de gracia `CLAIM` de 15 s y flujo interactivo de solicitud de liberación en los 15 idiomas.
- 🔌 **Puerto TCP USB/IP Personalizado (`#45`)**: Corregida la propagación de puerto en `VhciNativeClient` al conectar/desconectar y soporte completo en UI/CLI (`usbanywhere-ctl policy port <port>`).
- 🧹 **Correcciones de Lista de Servidores y Linux (`#46`, `#47`)**: Eliminadas entradas de servidores obsoletas, endurecido el descubrimiento de puertos USB en Linux, aviso claro para `NO_INSTANCIADO` y metadato Avahi `platform=linux`.
- 🔒 **Endurecimiento de Túnel TLS**: Añadido TCP `NoDelay`, keep-alive (`20/5/3`), `AllowRenegotiation = false` y timeout de handshake de 10 s (`ConfigureTunnelSocket`).
- 🔄 **Submódulos Sincronizados**: Actualizado a `USBAnywhere-Server v3.7.0` (Windows y macOS) y `USBAnywhere-Android v4.0.0`.

## 🆕 Novedades en v4.0.0

- 🛡️ **Guarda de Protocolo Cero-Alloc y `bInterval` High-Speed (`UsbipWireGuard`)**: Validación estricta de límites de payload/framing y cálculo exponencial de microframes `bInterval` para High-Speed con tests unitarios.
- 🖥️ **Autoarranque y Notificaciones en Bandeja (15 Idiomas)**: Añadidos interruptores de **Iniciar con Windows** y **Notificaciones de escritorio** en el menú de la bandeja del sistema, traducidos a los 15 idiomas.
- 🔄 **Submódulos Servidor y Android `v3.6.1` Sincronizados**: Incluye `USBAnywhere-Server v3.6.1` (Windows y paquete `.app` de macOS, LaunchAgent, protección `EP0` ante pausas y framing fragmentado) y `USBAnywhere-Android v3.6.1` (framing URB TCP fragmentado y acotación de `bInterval` HS).

## 🆕 Novedades en v3.7.0

- 🐧 **Interfaz de Escritorio Linux Unificada (`USBAnywhere.Linux`)**: Nuevo cliente y gestor de escritorio Avalonia para Linux con elevación Polkit, bandeja del sistema e i18n en 15 idiomas.
- 🔧 **Restauración de Drivers `usbip-host` y Limpieza de Sesiones**: Restaura automáticamente los drivers USB originales al desvincular y limpia sesiones USB/IP huérfanas.
- 🛡️ **Endurecimiento del Plano de Control y Paridad**: Rate-limit en control, liberación por inactividad, preparación dual-ABI y paridad en `usbanywhere-ctl`.
- 📦 **Pipeline Unificado y Dependencias**: Actualización de `Microsoft.Extensions.*` (`10.0.16`) y empaquetado de `USBAnywhere-Linux-v3.7.0.tar.gz` en la release.

## 🆕 Novedades en v3.6.8

- 🌐 **Interfaz en 15 Idiomas y Soporte RTL**: Autodetección del idioma del sistema con botón rápido **Inglés ↔ Sistema** en español, inglés, chino simplificado, japonés, coreano, alemán, francés, portugués, hindi, árabe (RTL con orden correcto de corchetes), ruso, italiano, indonesio, turco y polaco.
- 🔄 **Favoritos y Reconexión por `VID:PID` (`#41`)**: Los favoritos y la reconexión automática remapean el `BusID` remoto cuando cambia en Android o hubs USB (`Coincidir por VID:PID` en el menú contextual).
- 🏷️ **Mejor Identificación USB (`usb.ids.extra` + Fallback por Descriptores)**: Base extendida de IDs USB y respaldo con las cadenas del propio descriptor si el `VID:PID` no figura en `usb.ids`.
- 🎨 **Web Rediseñada y Reportes de Hardware**: Landing y guía de láser/impresión 3D renovadas, enlaces directos `/releases/latest` (`#34`) y plantilla de reporte de compatibilidad.
- 🔄 **Paridad del Ecosistema**: Sincronizado con `USBAnywhere-Server v3.5.8` (Windows y macOS) y `USBAnywhere-Android v3.5.5`.

## 🆕 Novedades en v3.6.7

- 🔌 **Destinos CLI más inteligentes para Moonlight / Sunshine / Apollo (`CliTargetResolver`, `#10`)**: `--connect` / `--attach` aceptan ahora IP, **hostname / mDNS** (`usbip-host.local`), nombre de servidor guardado o **dirección MAC** (resuelta por la tabla ARP local), y BusID **o `VID:PID`** (`045e:02fe`), resolviendo automáticamente el BusID remoto activo. `--disconnect-all` desconecta todo para comandos *Undo* limpios al cerrar el stream.
- 🖱️ **Corrección de desconexión con clic derecho (`ConnectedDeviceMatcher`)**: La lista principal empareja correctamente los puertos conectados al desconectar desde el menú contextual.
- 🐧 **Mantenimiento del servidor Linux (`usbanywhere-ctl update`)**: Nuevo actualizador en un comando; el instalador ya no hace actualizaciones parciales en Arch/Manjaro (`pacman -Syu`), la unidad systemd se recupera limpiamente al reiniciar y los Steam Controller / dongles Valve (`28de`) se liberan de `hid-steam` antes del bind.
- 🔥 **Guía para grabadoras láser e impresoras 3D**: Nuevo tutorial LightBurn / GRBL / OctoPrint (`docs/laser-3d-printing.html`, EN/ES) y manifiestos de empaquetado para Scoop y AUR.
- 🔄 **Paridad del ecosistema**: Sincronizado con `USBAnywhere-Server v3.5.7` (robustez `IOUSBHost` en macOS) y `USBAnywhere-Android v3.5.4` (diagnóstico HID/UVC, TCP keepAlive).

## 🆕 Novedades en v3.6.6

- 🩺 **Exportación de Logs de Diagnóstico en 1 Clic (`🩺 Exportar log`)**: Nuevo botón visible en la barra de Logs (además de `--export-diagnostics` por CLI y `usbanywhere-ctl export-logs` en Linux) que empaqueta `summary.txt`, `ui_activity.log` y los `.log` activos (tanto en modo portable como instalado), abre el Explorador con el `.zip` seleccionado y ofrece acceso directo a GitHub Issues.
- 🔄 **Paridad del Ecosistema**: Sincronizado con `USBAnywhere-Server v3.5.6` y `USBAnywhere-Android v3.5.3` (motor nativo `usbfs` sin root para Isochronous/`CLEAR_HALT`, filtro de hubs y dispositivos recordados).

## 🆕 Novedades en v3.6.4

- ⌨️ **Fix Automático Logitech Unifying / K400 (`LogitechUnifyingQuirk`)**: Saca automáticamente a los receptores Logitech Unifying (`046d:c52b`, `046d:c532`) del modo propietario Linux `hid-logitech-dj` al modo HID estándar de Windows tras conectar o reconectar por persistencia (acotado al bus VHCI para no tocar receptores físicos locales).
- 🎮 **Servidor Windows y macOS v3.5.4+ Sincronizado**: Añade resolución de nombres OEM de mandos/volantes/HOTAS, guard de baja latencia Pimax/Valve y transporte real `IOUSBHost` en macOS.
- 🙏 **Créditos**: Gracias al **[post en r/UsbAnywhere sobre el K400](https://www.reddit.com/r/UsbAnywhere/comments/1y9ctvj/fix_for_logitech_k400_connecting_but_not_working/)** y a **[@drowhunter](https://github.com/drowhunter)**!

## 🆕 Novedades en v4.0.0

- 🌐 **Localización EN/ES Completa (`#27`)**: Corregida la clave duplicada `btn_pair`, localizados `PairServerDialog` y los logs en tiempo de ejecución, y añadidos `[CustomMessages]` al instalador de Windows.
- 🔍 **Escaneo de Subred CIDR Real (`#28`)**: Lee la máscara real `IPv4Mask` de la interfaz (`/22`, `/23`, `/25`, etc.) para enumerar hosts y enviar probes UDP al broadcast real en lugar de asumir `/24`.
- 🏷️ **Versión en Barra de Título**: Muestra dinámicamente la versión actual en el título del Cliente Windows.

## 🆕 Novedades en v3.6.0
- 🔐 **Emparejamiento 6 dígitos / `UA2:` y Túnel TLS 1.3 con Certificate Pinning** - Emparejamiento en 1 clic (`PairServerDialog` + `--pair` CLI) y puente TLS automático por `SHA-256` en `UsbipService`.
- 🎬 **Streaming Handoff Multi-Proveedor y Modos por Dispositivo** - Detección automática y adjunto `only-during-stream` para **Sunshine, Apollo, Vibeshine, Vibepollo, Parsec y Steam Remote Play**.
- 🧩 **Aislamiento Multi-Sesión, API REST Local y Servidor MCP** - Aislamiento WTS (`SessionIsolationService`), API HTTP loopback (`127.0.0.1:13241`), servidor MCP stdio de 6 herramientas (`usbanywhere-mcp.py`) y guía de [Home Assistant](docs/HOME_ASSISTANT.md).
- 🔍 **Smart Favorites `[Rev:XXXX]` y Dual-ABI Driver `0.9.8.2`** - Desambiguación de dongles idénticos por revisión, desactivación automática de USB autosuspend en Linux, `--reset` pre-bind, drop-in systemd y nuevos iconos multi-resolución.

## 🆕 Novedades en v3.5.0

- 📌 **Persistencia en Kernel al Arrancar y Control de Reintentos (`VhciNativeClient.cs`)** - Guarda dispositivos en el driver `usbip2_ude` para reconectarlos automáticamente al iniciar Windows o detén reintentos activos desde el menú contextual.
- 🏷️ **Números de Serie USB Personalizados y Puertos del Hub Virtual (`KernelConfigService.cs`)** - Asigna un `Serial` persistente por dispositivo y ajusta la capacidad de puertos USB 2.0 / USB 3.0 del hub virtual (`30` / `30` por defecto).
- 🩺 **Paquete de Diagnóstico en 1 Clic (`KernelDiagnosticsService.cs`)** - Exporta un `.zip` con el estado del driver, puertos VHCI importados, configuración del hub y logs recientes.
- 🔒 **Endurecimiento API de Control Linux y Detección UAS (`usbanywhere-ctl` v3.5.0)** - Lista blanca `allowed_ips` opcional y autenticación HMAC `control_token` en tiempo constante (`policy allow-ip|deny-ip|set-token|clear-token`) sobre TCP `3241`, más aviso de compatibilidad `uas` en SSDs externos.

## 🆕 Novedades en v3.4.1 (Suite Multiplataforma USBAnywhere)

- 🔗 **Reenvío IPC a Instancia Única (`--connect` / `--attach`)** - Al ejecutar `USBAnywhere.exe --connect` o `--attach`, la orden se reenvía por pipe IPC a la instancia ya abierta sin duplicar ventanas.

- ⚡ **IOCTL Directo al Kernel VHCI y Eventos Push en Tiempo Real (`VhciNativeClient.cs`)** - Comunicación nativa por `DeviceIoControl` y lectura asíncrona `ReadFile` contra `usbip2_ude` (eliminando subprocesos `usbip.exe`, regex y hashes SHA-256 repetidos, con fallback automático a CLI y ajuste de icono en bandeja Windows 11).
- ⌨️ **Atajo Global (`Ctrl+Alt+D`) y Control CLI Headless** - Libera al instante todos los USB remotos desde el atajo configurable, el menú de bandeja `Desconectar todo` o la línea de comandos (`--disconnect-all`, `--disconnect <puerto>`, `--quit`).
- 🐧 **Modo Cliente Universal para Linux (`usbanywhere-ctl` v3.4.1)** - Soporte completo como cliente en Linux (SteamOS, Bazzite, Ubuntu, Debian, Mint, Arch, Fedora) mediante `vhci_hcd` con **On-Demand Dynamic Binding (`TCP 3241` `LIST`/`BIND`/`UNBIND`)** automático (`scan`, `remote`, `connect`, `disconnect`, `ports` + opciones `[9]` / `[0]` en el Dashboard interactivo).
- ⌨️ **Fix de Enumeración HID, Cadenas String e Intervalo en Android (`UrbSession.kt`)** - Deducción exacta de velocidad (`USB_SPEED_LOW`/`FULL`/`HIGH`), limpieza de `URB_SHORT_NOT_OK`, respaldo `rawDescriptors` (`0x01`/`0x02`/`0x03`/`0x21`), saneado de `bInterval == 0`, síntesis `0x22` HID y tolerancia ante stalls de `SET_IDLE`/`SET_PROTOCOL` para clientes Windows UDE.
- 📺 **Navegación D-Pad y Gamepad en Android TV / Nvidia Shield (`TvFocus.kt`)** - Control completo con mando a distancia o gamepad en todas las pestañas, interruptores y tarjetas de dispositivos.
- 🎮 **Desautorización de Interfaces de Audio DualSense y Diagnóstico `dwc_otg`** - Regla `udev` por clase (`ENV{DEVTYPE}=="usb_interface", ATTRS{idVendor}=="054c", ATTR{bInterfaceClass}=="01", ATTR{authorized}="0"`) compatible con todas las revisiones de firmware de DualSense (`0ce6`/`0df2`).
- ⚡ **Auto-Instalador SSH y Plug & Play en 1-Click** - Convierte cualquier Raspberry Pi, Debian o Ubuntu en un servidor USB/IP con exportación dinámica bajo demanda.
- 🏎️ **Selector Interactivo de Modos de Rendimiento (`⚡ Modo: Zero-Copy` / `🏎️ Modo: Low-Latency`)** - Alterna en vivo desde la barra de estado entre `zero-copy` y `low-latency` (callbacks WSK en kernel).
- 🛡️ **Drivers Certificados WHQL** - Controladores oficiales firmados por Microsoft para Windows 10/11 x64 compatibles con Aislamiento de Núcleo (Core Isolation / HVCI).
- 📦 **Modo Portable e Instalador Híbrido** - Las versiones ZIP guardan la configuración localmente; el instalador Inno Setup usa `%AppData%\USBAnywhere` e inicia silenciosamente en bandeja (`--minimized`).

---

## ✨ Características Principales

- 🔍 **Autodescubrimiento** - Escanea servidores USB/IP en tu red local en segundos con indicador de latencia `[ms]`
- ⚡ **Aprovisionamiento SSH 1-Click** - Instala e inicia `usbipd` en tu Raspberry Pi/Linux automáticamente
- 🌐 **Conexión por Internet** - Conecta desde cualquier lugar vía Tailscale, ZeroTier o WireGuard (NAT traversal)
- 🏎️ **Latencia Ajustable** - Botón en barra de estado para conmutar entre Zero-Copy y Low-Latency WSK
- 🔌 **Conexión en 1 Click y Desconexión Segura** - Libera puertos automáticamente al cerrar la app
- ⭐ **Favoritos y Auto-Reconexión** - Guarda dispositivos con reconexión automática (3 intentos) y perfil de latencia individual
- 📋 **Información de Hardware y Renombrado** - VID:PID, fabricante y producto de más de 25.000 dispositivos + nombres personalizados
- 🎨 **GUI Nativa WPF Moderna** - Interfaz fluida en .NET 9 con temas oscuro y claro en caliente
- 🌐 **Multi-idioma (15 Idiomas)** - Autodetección de idioma con botón **Inglés ↔ Sistema** en tiempo real y soporte RTL en árabe
- 🔄 **Auto-actualización Segura** - Descarga e instalación verificada mediante sumas criptográficas SHA-256 (`SHA256SUMS.txt`)

---

## 📦 Instalación

### Opción 1: Portable (Sin instalación)
1. Descarga desde [USBAnywhere Última Release](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest):
   - **Windows x64**: `USBAnywhere-vX.Y.Z-x64.zip`
   - **Windows ARM64**: `USBAnywhere-vX.Y.Z-arm64.zip` (Surface Pro X, Snapdragon X Elite, etc.)
   - **Cliente y Servidor Linux**: Ejecuta [`scripts/install-server.sh`](scripts/install-server.sh) (ver instalador de 1 línea abajo)
2. Extrae el ZIP en cualquier carpeta
3. Ejecuta `USBAnywhere.exe` como Administrador
4. ¡Listo!

### Opción 2: Instalador (x64 Recomendado)
1. Descarga `USBAnywhere_Setup_vX.Y.Z.exe` desde [USBAnywhere Última Release](https://github.com/oscarlosu-lab/USBAnywhere/releases/latest)
2. Ejecuta el instalador como Administrador
3. Sigue el asistente de instalación

### ⚠️ Usuarios ARM64
Los drivers ARM64 son **test-signed**. Ver `README_ARM64.md` en el ZIP para instrucciones sobre cómo habilitar Windows Test Mode.

---

## 🚀 Uso Rápido

1. **Escanear** - Click en `🔍 Escanear` para encontrar servidores en tu red
2. **Listar** - Click en `📋 Listar` para ver los dispositivos USB disponibles
3. **Conectar** - Doble-click en un dispositivo o click derecho → Conectar
4. **Desconectar** - Click derecho → Desconectar

### ⚡ Configurar Servidor Linux / Raspberry Pi en 1-Click
1. Haz click en `🔗 SSH` en la barra superior
2. Introduce el usuario de tu Raspberry Pi / Linux (ej. `pi` o `root`) y su IP
3. Pulsa **`⚡ 1-Click Auto-Instalar`** — instalará `usbip`, activará el módulo del kernel de forma persistente, iniciará el demonio y listará tus puertos USB automáticamente.

**O ejecuta el Instalador Plug & Play de 1 Línea en tu Linux / Raspberry Pi:**
```bash
curl -fsSL https://raw.githubusercontent.com/oscarlosu-lab/USBAnywhere/main/scripts/install-server.sh | sudo bash
```
> 💡 **100% Plug & Play (¡Igual que VirtualHere!):** Instala `usbipd`, crea el servicio `systemd` y añade una **regla `udev` hotplug** que **auto-exporta automáticamente cualquier USB en cuanto lo enchufas a la Raspberry Pi/Linux**, sin necesidad de escribir `usbip bind` a mano.

**Actualizar un Servidor Linux / Raspberry Pi ya instalado:**
```bash
usbanywhere-ctl update --check      # Comprueba si hay una versión más reciente disponible
sudo usbanywhere-ctl update         # Actualiza usbanywhere-ctl, unidades systemd y reglas udev (conserva /etc/usbanywhere)
sudo usbanywhere-ctl update --force # Fuerza la reinstalación aunque ya estés en la última versión
```

### 🐳 Servidor Docker / HomeLab / NAS (`docker-compose.yml`)
Despliega un servidor USB/IP Plug & Play en **Unraid, TrueNAS, Synology o Proxmox** usando [`docker/docker-compose.yml`](docker/docker-compose.yml):
```bash
git clone --recursive https://github.com/oscarlosu-lab/USBAnywhere.git && cd USBAnywhere/docker && docker compose up -d
```

### 🎮 Automatización CLI para Moonlight / Sunshine / Apollo / Playnite
Automatiza la conexión y liberación de mandos, volantes o dongles en los comandos **Do / Undo** de Sunshine/Apollo (admite IP, hostname/mDNS, dirección MAC, BusID o `VID:PID`):
```powershell
# Comando Do (al iniciar stream): conectar por IP, hostname mDNS, MAC, BusID o VID:PID (ej. Xbox Wireless Adapter 045e:02fe)
USBAnywhere.exe --minimized --connect 192.0.2.50 1-1.4
USBAnywhere.exe --minimized --connect usbip-host.local 045e:02fe
USBAnywhere.exe --minimized --connect dc:a6:32:aa:bb:cc vid:pid=054c:0df2

# Comando Undo (al cerrar stream): desconectar limpiamente todos los puertos USB/IP
USBAnywhere.exe --disconnect-all
```
> 🎧 **Android TV / Nvidia Shield — Dongles USB Audio (Sin Root):** Acepta el diálogo de permiso USB Host con el mando TV; tras suspensión profunda Android TV puede reiniciar la alimentación OTG (activa **Auto-Share** para dispositivos recordados o despierta/reconecta el dongle). El audio isócrono funciona sobre `usbfs` sin root, por lo que interfaces UAC2 de 24 bits/alto ancho de banda o bloqueos del Audio HAL del sistema pueden sufrir microcortes sin root.

### 🌐 Conexión por Internet (VPN)
1. Instala **[Tailscale](https://tailscale.com/download)** en Windows y en tu servidor
2. Click en `● VPN` para escanear peers con USB/IP activo (puerto 3240)
3. Selecciona el servidor remoto y pulsa Conectar

Ver [docs/VPN_INTERNET_ES.md](docs/VPN_INTERNET_ES.md) para la guía completa.

---

## 🐧 Configuración Manual del Servidor Linux (Opcional)

Compatible con **cualquier dispositivo Linux** con puertos USB (Raspberry Pi, Orange Pi, Banana Pi, OpenWRT, CrealityBox, Debian/Ubuntu x86/ARM):

**Debian / Ubuntu / Raspberry Pi OS:**
```bash
sudo apt update && sudo apt install -y usbip hwdata usbutils
sudo modprobe usbip_host
sudo usbipd -D
sudo usbip list -l
sudo usbip bind -b 1-1.4  # Sustituye por tu bus-id
```

**OpenWRT:**
```bash
opkg update && opkg install usbip-server kmod-usb-ohci
usbipd -D
```

Ver [docs/RASPBERRY_PI_SERVER_ES.md](docs/RASPBERRY_PI_SERVER_ES.md) para la guía detallada.

---

---

## 🔐 Firma de Código (Code Signing)

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

Los binarios oficiales de Windows se firman criptográficamente utilizando la SignPath Foundation para verificar su autenticidad, procedencia e integridad. Consulta nuestra [Política de Firma de Código](CODE_SIGNING_POLICY.md).

---

## 📄 Licencia

Este proyecto está bajo la licencia **GNU General Public License v3.0 (GPLv3)**.

> **USBAnywhere es 100% software libre y código abierto.** Eres libre de ejecutar, estudiar, compartir y modificar el software bajo los términos de la Licencia Pública General de GNU publicada por la Free Software Foundation.

Consulta el archivo [LICENSE](LICENSE) para ver el texto completo de la licencia.

## 🔗 Ecosistema USBAnywhere

| Componente | Plataforma / Rol | Descripción |
|---|---|---|
| **[USBAnywhere Cliente](https://github.com/oscarlosu-lab/USBAnywhere)** | 🖥️ Windows 10/11 (x64 / ARM64) | Conecta dispositivos USB remotos con drivers WHQL y motor WSK |
| **[USBAnywhere Servidor](https://github.com/oscarlosu-lab/USBAnywhere-Server)** | 🌐 Windows y 🍎 macOS | Servidor USB/IP 100% nativo de escritorio con GUI (Windows) y demonio Swift (macOS) |
| **[USBAnywhere Android](https://github.com/oscarlosu-lab/USBAnywhere-Android)** | 📱 Android y Android TV | Servidor USB/IP rootless, integración Sunshine y hápticos DualSense |
| **[ha-neat-scanner (Comunidad HACS)](https://github.com/skyu0221/ha-neat-scanner)** | 🏠 Home Assistant | Integración sin root para escáneres Neat ADF sobre USBAnywhere Android |
| **[Web Oficial](https://oscarlosu-lab.github.io/USBAnywhere/)** | 🌍 Portal Web | Guías interactivas, documentación y centro de descargas |
| **[Comunidad Reddit](https://www.reddit.com/r/UsbAnywhere/)** | 💬 r/UsbAnywhere | Soporte, debates, configuraciones de la comunidad y anuncios |
| **[Apoyar en Ko-fi](https://ko-fi.com/oscarlosu)** | ☕ Comunidad | Apoya el hosting, pruebas de hardware y desarrollo libre |

---

## ☕ Apoya el Proyecto

Si USBAnywhere te ha servido para tu simulador, streaming o taller maker sin cables por el suelo, considera [invitarnos a un café en Ko-fi](https://ko-fi.com/oscarlosu). Tu aportación apoya directamente los certificados de firma digital de drivers, nuevo hardware de prueba (SBCs, volantes, mandos) e infraestructura.

---

## 📜 Historia del Proyecto y Transparencia

USBAnywhere es un cliente USB/IP 100% nativo de código abierto en C# (.NET 9) para Windows y Linux que se comunica directamente por IOCTL con los drivers de kernel UDE (`usbip2_ude` / `usbip2_filter`) firmados WHQL por Microsoft sin modificar y la pila USB/IP de Linux (cero binarios de terceros en espacio de usuario), continuando el flujo multidispositivo iniciado por **OctoWrt**.

- **100% Código Abierto y Auditable**: Cada release se compila directamente desde el código público mediante GitHub Actions con hashes `SHA256SUMS.txt` verificables y dependencias documentadas.
- **Sin Telemetría Oculta ni Servicios Ocultos**: El cliente solo se comunica con los servidores USB/IP que configuras (más comprobaciones opcionales de actualización en GitHub Releases bajo tu confirmación).
- **Atribución Clara**: Todos los autores upstream, testers de la comunidad y colaboradores aparecen acreditados explícitamente abajo.

## 🙏 Créditos

| Proyecto | Autor | Contribución |
|----------|-------|--------------|
| [usbip-win2](https://github.com/vadimgrn/usbip-win2) | **Vadim Grn** | Drivers de kernel USB/IP UDE firmados por Microsoft (WHQL) sin modificar (`usbip2_ude` / `usbip2_filter`). |
| **Comunidad y Testers** | **[@drowhunter](https://github.com/drowhunter)**, **[@Syntax-Read3r](https://github.com/Syntax-Read3r)**, **[@DaydreamerPP](https://github.com/DaydreamerPP)**, **[@drxenonbloom](https://github.com/drxenonbloom)**, **[@zer0ish](https://github.com/zer0ish)**, **r/UsbAnywhere**, **@C-Losch**, **@50P15**, **@MaestroLiendre** | Inspiración de emparejamiento seguro mTLS (`#48`), inspiración de `device_filter.xml` USB persistente en Android, equipos multiusuario y puertos personalizados (`#44`/`#45`), favoritos VID:PID (`#41`), feedback `asInvoker` + elevación UAC bajo demanda, pruebas Logitech Unifying/K400 (`046d:c52b`/`c532`), validación SimRacing/Flight-Sim y reportes en hardware real. |
| [OctoWrt](https://github.com/ihrapsa/OctoWrt) | **ihrapsa** | Guía original para OpenWrt en CrealityBox. Inspiración para soporte de dispositivos embebidos. |
| [OctoWrt Fork](https://github.com/shivajiva101/OctoWrt) | **ShivaJiva** | Mantenimiento activo de OctoWrt. Releases actualizados para CrealityBox. |
| [USB/IP](https://www.kernel.org/doc/html/latest/usb/usbip_protocol.html) | **Linux Kernel** | Protocolo original USB/IP |
| **USBAnywhere** | **SnakeFoxu (OscarLosu)** | GUI .NET 9 WPF, Auto-Setup SSH 1-Click, integración VPN, modos de latencia y documentación |
