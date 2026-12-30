# 📖 Manual de Usuario de USBAnywhere v4.0.0

🌐 **Idioma / Language:** [English](USAGE_EN.md) | **Español**

## Interfaz Principal

```
╔═════════════════════════════════════════════════════════════════════════╗
║ 🌐 USBAnywhere v3.0 — Virtual USB Hub   [🌙] [ESP] [⬆️ Actualizar] 🟡🟢🔴║
╠═════════════════════════════════════════════════════════════════════════╣
║  Servidor: ┌──────────────┐ ┌──────────┐┌────────┐┌──────┐┌──────────┐  ║
║            │198.51.100.50  │ │🔍Escanear││📋Listar││🔗 SSH││ ● VPN    │  ║
║            └──────────────┘ └──────────┘└────────┘└──────┘└──────────┘  ║
╠═════════════════════════════════════════════════════════════════════════╣
║  🖥️ USB Hubs (3)                                                        ║
║   ├─ 🖧 198.51.100.50 (2) [2ms]                                          ║
║   │   ├─ 🎮 1-1.2: Sony Corp. : DualSense Wireless Controller (054c:0ce6)║
║   │   └─ 🏎️ 1-1.4: Logitech, Inc. : G29 Driving Force Wheel (046d:c24f) ║
║   └─ 🖧 198.51.100.105 (1) [4ms]                                         ║
║       └─ 💾 2-1: SanDisk Corp. : Ultra Flair 64GB USB 3.0 (0781:5591)   ║
║                                                                         ║
║  ☑️ Dispositivos Conectados (1)                                         ║
║   └─ 🔌 Puerto 00: 1-1.2: DualSense Wireless Controller ← 198.51.100.50  ║
║                                                                         ║
║  ⭐ Favoritos (2)                                                       ║
║   ├─ 🎮 1-1.2: DualSense Controller @ 198.51.100.50                      ║
║   └─ 🏎️ 1-1.4: G29 Driving Force @ 198.51.100.50                         ║
╠═════════════════════════════════════════════════════════════════════════╣
║ 📋 Log de Actividad                                          [Limpiar]  ║
╠─────────────────────────────────────────────────────────────────────────╣
║ [14:32:15] ☑ Conectado: 1-1.2 desde 198.51.100.50                        ║
║ [14:32:10] ℹ Escaneando red...                                          ║
║ [14:32:12] ☑ 2 servidor(es) encontrado(s)                               ║
╠═════════════════════════════════════════════════════════════════════════╣
║ ✓ Listo  [⚡ Modo: Zero-Copy]  Driver: Instalado ✓ [Instalar][Desinstalar]║
╚═════════════════════════════════════════════════════════════════════════╝
```

### Barra de Título (Estilo macOS)
```
┌────────────────────────────────────────────────────────────────────────┐
│ 🌐 USBAnywhere v3.0 — Virtual USB Hub   [🌙] [ESP] [⬆️ Actualizar] 🟡🟢🔴│
└────────────────────────────────────────────────────────────────────────┘
                                            │    │         │         │ │ │
                         Alternar Tema ─────┘    │         │         │ │ │
                         (Oscuro / Claro)        │         │         │ │ │
                                  Idioma ES/EN ──┘         │         │ │ │
                                            Buscar Update ─┘         │ │ │
                                                      Minimizar ─────┘ │ │
                                                      Maximizar ───────┘ │
                                                      Cerrar ────────────┘
```

### Panel de Servidor
```
┌──────────────────────────────────────────────────────────────────────┐
│ Servidor: [__198.51.100.50___] [🔍Escanear][📋Listar][🔗 SSH][ ● VPN] │
└──────────────────────────────────────────────────────────────────────┘
                │                    │          │        │       │
  IP del servidor│    Buscar en red ──┘          │        │       │
  (editable)     │    (escanea subred + [ms])    │        │       │
                 │                               │        │       │
                 │         Listar dispositivos ──┘        │       │
                 │         del servidor actual            │       │
                 │                                        │       │
                 │              Auto-Setup SSH 1-Click ───┘       │
                 │              para Raspberry Pi / Linux         │
                 │                                                │
                 │                     Conexión por Internet ─────┘
                 │                     (Tailscale/ZeroTier/WireGuard)
```

## Acciones Principales

### 🔍 Escanear
Busca servidores USB/IP en tu red local (puerto `3240`) y mide su latencia TCP en tiempo real (`[2ms]`).

### 📋 Listar
Muestra los dispositivos USB disponibles en todos los servidores descubiertos y en la IP indicada en el cuadro de texto.

### 🔗 SSH (y ⚡ 1-Click Auto-Instalar)
Abre el asistente SSH para Raspberry Pi / Linux. Incluye el botón **`⚡ 1-Click Auto-Instalar`** que instala `usbipd`, activa los módulos del kernel y configura la regla `udev` hotplug automáticamente.

### ● VPN
Escanea tus redes privadas virtuales (**Tailscale**, **ZeroTier** y **WireGuard**), comprueba qué nodos tienen el puerto `3240` activo y permite añadirlos al árbol principal con un clic.
Ver [VPN_INTERNET_ES.md](VPN_INTERNET_ES.md) para configuración completa.

---

## 🌐 Conexión a Servidores Multiplataforma

El cliente USBAnywhere se conecta de forma transparente a cualquier servidor USB/IP del ecosistema:

### 🍎 Conexión a un Servidor macOS
1. En tu Mac (Apple Silicon o Intel), ejecuta el instalador 1-click en Terminal:
   `ash
   curl -fsSL https://raw.githubusercontent.com/oscarlosu-lab/USBAnywhere-Server/main/scripts/install-server-mac.sh | sudo bash
   `
2. En USBAnywhere Client, introduce la IP del Mac (ej. 198.51.100.50) y pulsa **📋 Listar**.
3. Selecciona tu joystick, volante de SimRacing o mando y pulsa **▶️ Conectar**.
4. Consulta el [Manual de macOS](https://github.com/oscarlosu-lab/USBAnywhere-Server/blob/main/docs/USAGE_MACOS_ES.md) para más opciones.

### 🖥️ Conexión a un Servidor Windows de Escritorio
1. Ejecuta USBAnywhere-Server.exe en el PC emisor y pulsa **📤 Compartir** en los dispositivos deseados.
2. En USBAnywhere Client, pulsa **🔍 Escanear** para auto-descubrirlo, o escribe su IP y pulsa **📋 Listar**.
3. Selecciona el dispositivo y pulsa **▶️ Conectar**.

### 🐧 Conexión a un Servidor Linux / Raspberry Pi
1. Utiliza el botón **⚡ Auto-Configurar 1-Click** en el asistente SSH, o ejecuta install-server.sh en el host.
2. El servidor aparecerá automáticamente en el árbol de dispositivos con medición de latencia en tiempo real.
3. Mantenlo al día con `sudo usbanywhere-ctl update` (los Steam Controller se liberan de `hid-steam` automáticamente antes del bind).

### 📱 Conexión a un Servidor Android
1. Abre la app USBAnywhere Android en tu móvil o Android TV.
2. Introduce la IP del dispositivo Android en el cliente y pulsa **📋 Listar** para enlazar mandos o DACs.

---

## Menú Contextual (Clic Derecho)

```
┌───────────────────────────────────────────────┐
│ 🎮 1-1.2: DualSense Wireless Controller       │ ← Click derecho aquí
└───────────────────────────────────────────────┘
                        │
                        ▼
            ┌─────────────────────────┐
            │ ▶️ Conectar             │
            │ ⏹️ Desconectar          │
            ├─────────────────────────┤
            │ ⭐ Añadir a Favoritos   │
            │ ❌ Quitar de Favoritos  │
            │ 🗑️ Quitar servidor      │
            ├─────────────────────────┤
            │ 📋 Propiedades          │
            │ ✏️ Renombrar            │
            └─────────────────────────┘
```

| Opción | Descripción |
|--------|-------------|
| ▶️ Conectar | Conecta el dispositivo USB remoto (o favorito) a tu PC |
| ⏹️ Desconectar | Libera el dispositivo USB conectado |
| ⭐ Añadir a Favoritos | Guarda el dispositivo para reconexión rápida (con desambiguación `[Rev:XXXX]`) |
| ❌ Quitar de Favoritos | Elimina el dispositivo de la lista de favoritos |
| 🔍 Coincidir por VID:PID | Activa el remapeo automático de BusID por `VID:PID` cuando cambia el puerto en Android o hubs USB (`v4.0.0`, activado por defecto) |
| 🎬 Modo de conexión | Elige `always`, `only-during-stream` (auto-conexión durante stream) o `manual` (`v4.0.0`) |
| 🗑️ Quitar servidor | Elimina el servidor del árbol |
| 📋 Propiedades | Muestra información detallada (`VID:PID`, fabricante, producto, puerto local) |
| ✏️ Renombrar | Asigna un nombre personalizado persistente al dispositivo (`VID:PID`) |

## Atajos

- **Atajo global (`Ctrl+Alt+D`, configurable en `config.json`)** → Desconectar inmediatamente todos los dispositivos USB/IP conectados (ideal para Moonlight / Sunshine / KVM)
- **Doble-click** en dispositivo (en `USB Hubs` o `Favoritos`) → Conectar
- **Doble-click** en dispositivo conectado → Desconectar
- **Enter** en campo IP → Listar dispositivos

## Favoritos y Modos de Rendimiento

Los favoritos se guardan de forma atómica en `config.json` y se reconectan automáticamente (hasta 3 intentos) si la conexión de red sufre microcortes. Con **Coincidir por VID:PID** activado (por defecto), tanto la reconexión automática como la conexión manual desde Favoritos remapean automáticamente al nuevo BusID activo si el servidor (por ejemplo Android `usbfs` o un hub USB) reenumera el dispositivo en otro puerto.

### ⚡ Modos de Rendimiento USB/IP (Conmutador en Barra de Estado)

Puedes alternar el modo de recepción del driver en cualquier momento pulsando el botón **`[⚡ Modo: Zero-Copy]`** / **`[🏎️ Modo: Low-Latency]`** en la barra de estado inferior:

| Modo | Ideal para | Descripción técnica |
|---|---|---|
| **⚡ Modo: Zero-Copy** *(Predeterminado)* | Discos duros, pendrives, webcams HD, SDR | Utiliza buffers de red directos sin copia intermedia (`--receive-mode=zero-copy`), logrando el máximo ancho de banda posible. |
| **🏎️ Modo: Low-Latency** | Mandos gaming, volantes SimRacing, ratones, teclados, HID | Basado en callbacks de eventos WSK a nivel de kernel de Windows (`--receive-mode=low-latency`). Minimiza la latencia de entrada para periféricos interactivos de alta tasa de sondeo. |

### 🔌 Desconexión Limpia Automática

Al cerrar la aplicación, apagar el PC (`AutoDetachOnExit: true`) o desinstalar los drivers, USBAnywhere libera y desacopla ordenadamente todos los puertos USB activos antes de finalizar. Esto garantiza que el servidor Linux nunca deje los puertos en estado bloqueado (*busy*).

## 🖥️ System Tray (Bandeja del Sistema) y Arranque Desatendido

- **☑️ Iniciar minimizado en bandeja**: Casilla seleccionable en la barra inferior (y en el menú de bandeja) para que la aplicación arranque directamente oculta en segundo plano sin mostrar ventana al iniciar Windows, manteniendo los dispositivos USB conectados permanentemente.
- Al **minimizar** (o iniciar con `--minimized` / `-m`), la aplicación se oculta en la bandeja del sistema.
- **Doble-click** en el icono de la bandeja para restaurar la ventana en cualquier momento.
- **Click derecho** para menú rápido: `📡 Escanear red`, `🔌 Desconectar todo`, `☑️ Iniciar minimizado en bandeja`, `🔼 Mostrar USBAnywhere`, `❌ Salir`.
- **Comandos CLI Headless (Do & Undo para Sunshine / Apollo / Moonlight):**
  - **Do (Conectar):** `USBAnywhere.exe --minimized --connect <ip|hostname|mac> <busid|vid:pid>` (o `--attach`), p. ej. `--connect usbip-host.local 045e:02fe` (resuelve automáticamente el BusID remoto por `VID:PID`).
  - **Undo (Desconectar):** `USBAnywhere.exe --disconnect-all` (o `--disconnect <puerto>` / `--quit`).
- **Nota USB Audio en Android TV / Nvidia Shield:** Concede el permiso USB Host en el diálogo de TV; tras suspensión profunda Android TV puede cortar la alimentación OTG (usa Auto-Share o reconecta al despertar), y el modo isócrono `usbfs` sin root tiene límites de ancho de banda/Audio HAL en dongles UAC2 de alta tasa.
- **Menú Contextual de Kernel y Diagnóstico (`v4.0.0`):** Clic derecho en el árbol de dispositivos para abrir `🏷️ Número de serie USB...`, `📌 Persistencia Kernel (Boot)`, `🛑 Detener reintentos de kernel`, `⚙️ Puertos Hub Virtual...` y `🩺 Exportar diagnóstico...`.
- **Eventos Kernel en Tiempo Real:** El cliente escucha eventos de estado del driver `usbip2_ude` vía `DeviceIoControl` / `ReadFile` asíncrono para reflejar conexiones y desconexiones al instante sin lanzar subprocesos periódicos.

## 🔧 Barra de Estado y Ciclo de Vida de Drivers

```
╔══════════════════════════════════════════════════════════════════════════╗
║ ✓ Listo  [⚡ Modo: Zero-Copy]  Driver: Instalado ✓ [Instalar][Desinstalar]║
╚══════════════════════════════════════════════════════════════════════════╝
```

- **Instalar**: Limpia cualquier nodo virtual residual e instala los drivers certificados WHQL (`usbip2_filter.inf` y `usbip2_ude.inf`) creando el controlador emulado `ROOT\USBIP_WIN2\UDE`.
- **Desinstalar**: Desconecta primero los dispositivos USB/IP activos, elimina el nodo virtual UDE y limpia los paquetes del `DriverStore` de forma segura en dos fases sin afectar a tus concentradores USB 3.0 físicos ni a otros adaptadores virtuales (como Parsec).
- **Driver temporal** (casilla, desactivada por defecto): instala los drivers al abrir USBAnywhere si no hay ninguno presente (`FALTANTE`) y, al cerrarlo, desconecta los dispositivos y los desinstala. Nunca borra paquetes ya presentes en el `DriverStore` y persiste la propiedad para recuperarse tras un cierre inesperado en el siguiente arranque.

## 🛡️ Persistencia en Arranque, Seriales USB, Puertos del Hub y Diagnóstico (`v4.0.0`)

- **Persistencia en Kernel al Arrancar**: Guarda dispositivos USB en la configuración del driver `usbip2_ude` para reconectarlos automáticamente al iniciar Windows.
- **Números de Serie USB Personalizados**: Asigna un `Serial` personalizado por dispositivo para mantener estables puertos COM, mandos o dongles de licencia.
- **Capacidad de Puertos del Hub Virtual**: Configura el número de puertos USB 2.0 y USB 3.0 del hub virtual (`30` / `30` por defecto).
- **Paquete de Diagnóstico en 1 Clic (`v4.0.0`)**: Pulsa **`🩺 Exportar log`** en la cabecera del panel de Log (o ejecuta `USBAnywhere.exe --export-diagnostics`) para guardar un `.zip` con el estado del driver, puertos VHCI importados, configuración del hub y los `.log` detallados (modo portable e instalado), abrirlo en el Explorador y abrir GitHub Issues opcionalmente. En Linux/macOS ejecuta `usbanywhere-ctl export-logs`.

## 🔐 Emparejamiento, TLS 1.3 Pinning, Handoff de Streaming y Automatización (`v4.0.0`)

- **Emparejamiento 6 Dígitos / `UA2:` y Túnel TLS 1.3 (`TCP 3243`)**: Pulsa **🔐 Emparejar** (o ejecuta `USBAnywhere.exe --pair <host> <código>`) para vincular servidores Windows, macOS, Linux o Android mediante códigos de 6 dígitos o tokens QR `UA2:`. Una vez emparejado, `UsbipService` abre automáticamente un puente loopback TLS 1.2/1.3 con pinning SHA-256 sobre `TCP 3243`.
- **Handoff Multi-Proveedor (`only-during-stream`)**: Detecta **Sunshine, Apollo, Vibeshine, Vibepollo, Parsec y Steam Remote Play** y conecta/desconecta automáticamente los favoritos configurados con `only-during-stream`. Fuera de un stream, estos favoritos no se reconectan en segundo plano.
- **Aislamiento Multi-Sesión WTS**: Garantiza que cada puerto conectado pertenezca a la sesión activa de Windows y evita reconexiones automáticas en sesiones bloqueadas o desconectadas.
- **API REST Local (`127.0.0.1:13241`), Servidor MCP y CLI JSON Headless**: Activa la API local en la barra inferior (`📋 Token` copia el token Bearer), usa `usbanywhere-mcp.py` (6 herramientas), ejecuta `USBAnywhere.exe --status --json` / `--doctor --json` sin UAC o consulta [HOME_ASSISTANT.md](HOME_ASSISTANT.md).
- **Puerto TCP USB/IP Personalizado (`host:port`)**: Introduce `host:port` o `[ipv6]:port` (ej. `usb-host.local:8000` o `198.51.100.10:8000`) en el cliente Windows/Linux, `--connect` o favoritos manteniendo control/descubrimiento en el puerto `3241`. En servidor Linux usa `usbanywhere-ctl policy port <puerto>` (y reinicia), en Windows Server configura **Puerto TCP USB/IP** en Ajustes (reenvío transparente a `127.0.0.1:3240`), y macOS/Android permiten cambiarlo directamente desde Ajustes.

---

## 📚 Más Información

- **[VR_FACIAL_TRACKER_GUIDE_ES.md](VR_FACIAL_TRACKER_GUIDE_ES.md)** - Guía de optimización para Realidad Virtual, HTC Vive Facial Tracker y Webcams (VRChat / VRCFaceTracking)
- **[README_ES.md](../README_ES.md)** - Instalación y características principales
- **[RASPBERRY_PI_SERVER_ES.md](RASPBERRY_PI_SERVER_ES.md)** - Configurar servidor en Raspberry Pi / Linux
- **[VPN_INTERNET_ES.md](VPN_INTERNET_ES.md)** - Conexión remota por Internet (Tailscale / ZeroTier / WireGuard)
- **[CHANGELOG.md](../CHANGELOG.md)** - Historial completo de versiones

## Mantenimiento del Servidor Linux (`v4.0.0`)

- **Actualizar en un comando**: `sudo usbanywhere-ctl update` busca en GitHub una versión más nueva del servidor, verifica el script de instalación y lo aplica tras confirmar `[y/N]` (`--check` solo informa; `--force` reinstala servicios y reglas).
- **Arch / Manjaro**: El instalador ya no hace actualizaciones parciales (`pacman -Sy`); usa una actualización completa (`pacman -Syu`) para evitar romper librerías del sistema.
- **systemd**: La unidad del servicio se recupera limpiamente tras reinicios o fallos (`systemctl restart`).
- **Steam Controller / dongles Valve (`28de`)**: Antes del bind, el servidor libera las interfaces del driver `hid-steam` y reinicia el dispositivo para que salga del *lizard mode* al conectarlo en el cliente.

## Uso multiusuario y equipos compartidos

Para oficinas o laboratorios compartidos (por ejemplo, dongles USB de licencia usados por varios equipos):

- **Modo estricto solo compartidos**: activa **Exponer solo dispositivos compartidos explícitamente** en **Ajustes** del servidor Windows, o ejecuta `usbanywhere-ctl policy only-shared on` en Linux (`off` para reactivar el enlace bajo demanda). Los clientes solo verán los dispositivos compartidos manualmente y se bloqueará el `BIND` bajo demanda sobre el resto de puertos.
- **Alias compartidos en el servidor**: haz clic derecho en un dispositivo del servidor Windows → **Establecer alias...**, o ejecuta `usbanywhere-ctl policy nickname <vid:pid:serial|bus:busid|vid:pid> "<Etiqueta>"` en Linux (`--clear` para eliminar). Se indexan por `VID:PID:Serial` cuando el dispositivo tiene serie USB real (con fallback a `bus:<busid>` / `VID:PID`) y se envían automáticamente a todos los clientes.
- **Visibilidad de ocupación y Solicitar liberación**: los dispositivos usados por otro puesto muestran un candado con el nombre del equipo y el tiempo de sesión. Haz clic derecho → **Solicitar liberación** (o intenta conectar y confirma) para enviar un aviso al equipo que lo tiene conectado y que pueda cederlo en un clic.

## 📸 Capturas Reales (v4.0.0)

| Windows Cliente (Oscuro) | Windows Cliente (Claro) |
|---|---|
| ![USBAnywhere v4.0.0 Windows Dark](assets/captures/capture_01_mainwindow_dark.png) | ![USBAnywhere v4.0.0 Windows Light](assets/captures/capture_04_mainwindow_light.png) |

| Emparejamiento mTLS 1.3 (Puerto 3243) | Cliente/Servidor Linux (Avalonia GUI) |
|---|---|
| ![USBAnywhere v4.0.0 mTLS Pairing](assets/captures/capture_05_mtls_pairing.png) | ![USBAnywhere v4.0.0 Linux GUI](assets/captures/capture_06_linux_gui.png) |

| Asistente SSH Linux / Raspberry Pi | Red VPN (Tailscale / ZeroTier) |
|---|---|
| ![USBAnywhere v4.0.0 SSH Setup](assets/captures/capture_02_ssh_dialog.png) | ![USBAnywhere v4.0.0 VPN Peers](assets/captures/capture_03_vpn_dialog.png) |

> **Novedades clave en v4.0.0**: Emparejamiento mutuo TLS 1.3/1.2, interfaz gráfica unificada para Linux (Avalonia), drivers nativos WHQL `usbip2_ude`, 15 idiomas con cambio rápido EN↔Sistema y diagnóstico en 1 clic sin fugas de red.

