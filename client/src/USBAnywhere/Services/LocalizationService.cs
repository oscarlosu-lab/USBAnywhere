using USBAnywhere.Services.Interfaces;

namespace USBAnywhere.Services;

/// <summary>
/// Localization service - translation dictionaries for the 15 supported UI languages.
/// ES/EN live here; the remaining languages are in LocalizationService.Languages.cs.
/// </summary>
public partial class LocalizationService : ILocalizationService
{
    /// <summary>UI languages supported by the app (BCP-47 codes).</summary>
    public static readonly string[] SupportedLanguages =
    {
        "es", "en", "zh-CN", "ja", "ko", "de", "fr", "pt", "hi", "ar", "ru", "it", "id", "tr", "pl"
    };

    private readonly Dictionary<string, Dictionary<string, string>> _translations;

    public LocalizationService()
    {
        _translations = new Dictionary<string, Dictionary<string, string>>
        {
            ["es"] = new Dictionary<string, string>
            {
                // Window & Title Bar
                ["title_main"] = "USBAnywhere",
                ["subtitle_main"] = "USB Virtual sobre IP",
                ["tooltip_lang"] = "Cambiar idioma: inglés ↔ idioma del sistema",
                ["tooltip_theme"] = "Cambiar tema (Oscuro/Claro)",
                ["tooltip_update"] = "Buscar actualizaciones",
                ["tooltip_minimize"] = "Minimizar a la bandeja",
                ["tooltip_maximize"] = "Maximizar / Restaurar",
                ["tooltip_close"] = "Cerrar",

                // Buttons
                ["btn_scan"] = "🔍 Escanear",
                ["btn_refresh"] = "📋 Listar",
                ["btn_ssh"] = "🔗 SSH",
                ["btn_vpn"] = "📡 VPN",
                ["btn_pair"] = "🔐 Emparejar",
                ["btn_update"] = "⬆️ Buscar actualizaciones",
                ["btn_install_drivers"] = "Instalar",
                ["btn_uninstall_drivers"] = "Desinstalar",

                // Labels
                ["lbl_server"] = "Servidor:",
                ["lbl_drivers"] = "Drivers: ",

                // TreeView nodes
                ["node_hubs"] = "🖥️ Concentradores USB",
                ["node_connected"] = "☑️ Dispositivos Conectados",
                ["node_favorites"] = "⭐ Favoritos",

                // Status
                ["status_ready"] = "✓ Listo",
                ["status_scanning"] = "Escaneando...",
                ["status_listing"] = "Listando dispositivos en",
                ["status_listing_servers"] = "Listando dispositivos en {0} servidor(es)...",
                ["status_connecting"] = "Conectando",
                ["status_disconnecting"] = "Desconectando",
                ["status_servers_found"] = "servidor(es) encontrado(s)",
                ["status_devices_found"] = "dispositivo(s)",
                ["status_devices_on_servers"] = "✓ {0} dispositivo(s) en {1} servidor(es)",
                ["status_no_server"] = "No se encontró servidor en la subred",
                ["status_error"] = "Error",

                // Log
                ["log_title"] = "📋 Registro de Actividad",
                ["log_clear"] = "Limpiar",
                ["log_connected"] = "Conectado",
                ["log_disconnected"] = "Desconectado",
                ["log_scan_start"] = "Escaneando red...",
                ["log_scan_found"] = "{0} servidor(es) encontrado(s)",
                ["log_scan_none"] = "Ningún servidor encontrado",
                ["log_error"] = "Error",
                ["log_app_start"] = "Aplicación iniciada",
                ["log_usb_conflict"] = "{0} está abierto en este PC y puede quedarse con los dispositivos USB. Si alguno no conecta, ciérralo y vuelve a intentarlo.",
                ["log_detaching_on_exit"] = "Desconectando dispositivos activos antes de salir...",
                ["log_mode_lowlatency"] = "🏎️ Modo Low-Latency WSK activado (ideal para SimRacing / Mandos / HID)",
                ["log_mode_zerocopy"] = "⚡ Modo Zero-Copy activado (ideal para Almacenamiento / Cámaras)",
                ["log_version_compare"] = "Versión actual: v{0} | Última: v{1} | Actualización disponible: {2}",
                ["log_already_favorite"] = "El dispositivo ya está en favoritos",
                ["log_device_renamed"] = "Dispositivo renombrado: {0}",
                ["log_connection_lost_detail"] = "Conexión perdida: {0}/{1}",
                ["log_connection_restored_detail"] = "Conexión restaurada: {0}/{1}",

                // Context menu
                ["menu_connect"] = "▶️ Conectar",
                ["menu_disconnect"] = "⏹️ Desconectar",
                ["menu_add_favorite"] = "⭐ Añadir a Favoritos",
                ["menu_remove_favorite"] = "❌ Quitar de Favoritos",
                ["menu_remove_server"] = "🗑️ Quitar servidor",
                ["menu_properties"] = "📋 Propiedades",
                ["menu_rename"] = "✏️ Renombrar",
                ["menu_request_release"] = "📨 Solicitar liberación",
                ["status_in_use_by"] = "En uso por {0} ({1})",
                ["error_device_busy"] = "{0} está en uso en el equipo que lo comparte o por otro cliente. Cierra los programas que lo usan y vuelve a intentarlo.",
                ["prompt_in_use_title"] = "Dispositivo en uso",
                ["prompt_in_use_request"] = "El dispositivo '{0}' ({1}) está actualmente en uso por {2} ({3}).\n\n¿Deseas enviar una solicitud de liberación?",
                ["log_release_request_sent"] = "📨 Solicitud de liberación enviada para {0} (en uso por {1}).",
                ["log_release_request_accepted"] = "✅ {0} ({1}) ha sido liberado por {2}. Ya está libre.",
                ["log_release_request_declined"] = "⛔ {2} rechazó la solicitud de liberación para {0} ({1}).",
                ["log_release_request_expired"] = "⌛ La solicitud de liberación para {0} ({1}) ha caducado.",
                ["log_disconnected_by_owner"] = "⛔ El dueño de {0} desconectó {1}. Reconexión automática detenida.",
                ["log_release_not_in_use"] = "ℹ️ El dispositivo {0} no aparece ocupado actualmente.",
                ["prompt_release_incoming_title"] = "Solicitud de liberación de USB",
                ["prompt_release_incoming_msg"] = "{0} solicita que liberes '{1}' ({2}).\n\n¿Desconectar y ceder el dispositivo ahora?",
                ["menu_set_serial"] = "🏷️ Número de serie USB...",
                ["menu_kernel_persist"] = "📌 Persistencia Kernel (Boot)",
                ["menu_stop_attach_retries"] = "🛑 Detener reintentos de kernel",
                ["menu_hub_ports"] = "⚙️ Puertos Hub Virtual...",
                ["menu_export_diagnostics"] = "🔧 Exportar diagnóstico...",
                ["btn_export_log"] = "🔧 Exportar log",
                ["tooltip_export_log"] = "Exportar paquete ZIP de diagnóstico detallado para soporte",
                ["diag_export_title"] = "Diagnóstico exportado",
                ["diag_export_prompt"] = "Paquete de diagnóstico guardado en:\n{0}\n\nSe ha abierto la carpeta con el archivo seleccionado para que puedas arrastrarlo a Discord o GitHub.\n\n¿Quieres abrir la página de Issues en GitHub para reportarlo ahora?",
                ["diag_export_failed"] = "Error al exportar diagnóstico: {0}",
                ["menu_attach_mode"] = "🎬 Modo de conexión",
                ["menu_attach_always"] = "Siempre (always)",
                ["menu_attach_stream"] = "Solo durante stream (only-during-stream)",
                ["menu_attach_manual"] = "Manual (manual)",
                ["menu_match_vid_pid"] = "🏷️ Vincular por VID:PID",
                ["driver_installed"] = "Instalado ✓",
                ["driver_not_instantiated"] = "No instanciado",
                ["driver_not_installed"] = "No instalado",
                ["mode_zerocopy"] = "⚡ Modo: Zero-Copy",
                ["mode_lowlatency"] = "🏎️ Modo: Low-Latency",

                // Update
                ["update_checking"] = "Buscando actualizaciones...",
                ["update_available"] = "Nueva versión disponible",
                ["update_current"] = "Tienes la última versión",
                ["update_download"] = "Descargar e instalar",
                ["update_error"] = "Error al buscar actualizaciones",
                ["update_downloading"] = "Descargando actualización...",
                ["update_banner_title"] = "Nueva versión disponible: v{0}",
                ["update_btn_now"] = "Actualizar ahora",
                ["update_btn_postpone"] = "Posponer",
                ["update_btn_skip"] = "No actualizar",
                ["chk_auto_check_updates"] = "Comprobar actualizaciones al iniciar",
                ["msg_update_title"] = "Actualización Disponible",
                ["msg_update_prompt"] = "Nueva versión disponible: v{0}\n\n{1}\n\n¿Desea descargar e instalar la actualización?",

                // Device Properties & Rename Dialogs
                ["props_title"] = "Propiedades del Dispositivo",
                ["props_busid"] = "Bus ID",
                ["props_server"] = "Servidor",
                ["props_desc"] = "Descripción",
                ["props_vidpid"] = "VID:PID",
                ["props_vendor"] = "Fabricante",
                ["props_product"] = "Producto",
                ["rename_title"] = "Renombrar Dispositivo",
                ["rename_prompt"] = "Renombrar dispositivo {0}:{1}\n\nNuevo nombre:",

                // Dialogs
                ["enter_ip"] = "Introduce una IP de servidor",
                ["enter_ip_ssh"] = "Introduce la IP del servidor para SSH",
                ["app_already_running"] = "USBAnywhere ya está en ejecución.\nRevisa la bandeja del sistema.",
                ["app_admin_error"] = "No se pudo elevar a administrador:\n{0}",

                // SSH Dialog
                ["ssh_title"] = "SSH - Configurar Servidor USB/IP",
                ["ssh_instructions"] = "📋 Instrucciones para Linux / Raspberry Pi / Armbian:",
                ["ssh_step1"] = "1. Instalar paquetes:",
                ["ssh_step2"] = "2. Cargar módulo del kernel:",
                ["ssh_step3"] = "3. Iniciar servicio:",
                ["ssh_step4"] = "4. Ver dispositivos USB disponibles:",
                ["ssh_step5"] = "5. Exportar dispositivo (ej: 1-1.4):",
                ["ssh_step6"] = "6. Auto-inicio (o usa el botón 1-Click Auto-Instalar):",
                ["ssh_user"] = "Usuario:",
                ["ssh_connect"] = "🔗 Conectar",
                ["ssh_copy"] = "📋 Copiar comando",
                ["ssh_copied"] = "✓ ¡Copiado!",
                ["ssh_auto_setup"] = "⚡ 1-Click Auto-Instalar",
                ["ssh_close"] = "Cerrar",
                ["ssh_invalid_chars"] = "Se detectaron caracteres no válidos en el usuario o IP.",
                ["ssh_security_title"] = "Aviso de Seguridad",

                // VPN Dialog
                ["vpn_title"] = "VPN / Red Remota",
                ["vpn_status"] = "Estado de la red:",
                ["vpn_checking"] = "Comprobando...",
                ["vpn_online"] = "Conectado",
                ["vpn_offline"] = "Desconectado",
                ["vpn_peers"] = "Nodos (Peers) en la red:",
                ["vpn_no_peers"] = "No hay nodos en línea",
                ["vpn_add_all"] = "Añadir Todos",
                ["vpn_connect"] = "Conectar",
                ["vpn_info"] = "ℹ️ Conecta con tus servidores remotos vía Tailscale o ZeroTier",

                // System Tray
                ["tray_scan"] = "Escanear red",
                ["tray_disconnect_all"] = "Desconectar Todo (Ctrl+Alt+D)",
                ["tray_start_minimized"] = "Iniciar minimizado en bandeja",
                ["tray_start_windows"] = "Iniciar con Windows",
                ["tray_notifications"] = "Notificaciones de escritorio",
                ["chk_start_minimized"] = "Iniciar minimizado en bandeja",
                ["tray_auto_detach_sleep"] = "Desconectar al suspender",
                ["chk_auto_detach_sleep"] = "Desconectar al suspender",
                ["chk_local_api"] = "API Local :13241",
                ["btn_copy_token"] = "📋 Token",
                ["chk_session_isolation"] = "Aislamiento de sesión",
                ["chk_temp_driver"] = "Driver temporal",
                ["tooltip_temp_driver"] = "Instala los drivers al abrir USBAnywhere y los desinstala al cerrarlo (solo si los instaló esta sesión)",
                ["tray_show"] = "Mostrar USBAnywhere",
                ["tray_exit"] = "Salir",
                ["tray_minimized"] = "Minimizado en la bandeja del sistema",
                ["notify_connected"] = "Dispositivo conectado",
                ["notify_connection_lost"] = "Conexión perdida",
                ["notify_reconnected"] = "Reconexión exitosa",

                // Favorites
                ["log_favorite_added"] = "Dispositivo añadido a favoritos",
                ["log_favorite_removed"] = "Dispositivo eliminado de favoritos",

                // Activity Log Messages
                ["log_tray_init_error"] = "No se pudo inicializar el icono de la bandeja: {0}",
                ["log_scanning_subnet"] = "Escaneando subred {0}...",
                ["log_paired_success"] = "Emparejado con {0}",
                ["log_api_token_copied"] = "Token Bearer de API Local copiado al portapapeles",
                ["log_attach_mode_updated"] = "Modo de conexión para {0} -> {1}",
                ["log_match_vid_pid_updated"] = "Vinculación por VID:PID para {0} -> {1}",
                ["pair_title"] = "🔐 Emparejar Servidor (UA2 / Código 6 dígitos)",
                ["pair_ua2_label"] = "Token UA2 (opcional, rellena todo automáticamente):",
                ["pair_host_label"] = "Host / IP del Servidor:",
                ["pair_code_label"] = "Código (6 dígitos):",
                ["pair_tls_check"] = "Activar Túnel TLS 1.3 con Certificate Pinning (puerto 3243)",
                ["pair_btn_cancel"] = "Cancelar",
                ["pair_btn_confirm"] = "🔐 Emparejar",
                ["pair_status_ua2_valid"] = "Token UA2 válido para {0} ({1})",
                ["pair_status_pairing"] = "Emparejando...",
                ["pair_status_paired"] = "Emparejado con {0} (SHA-256: {1}...)",
                ["pair_tab_legacy"] = "UA2 / 6 dígitos",
                ["pair_tab_mtls"] = "mTLS (Android / Cert)",
                ["pair_mtls_pc_pin"] = "Huella SHA-256 de este PC:",
                ["pair_mtls_copy"] = "Copiar SHA-256",
                ["pair_mtls_copied"] = "Huella SHA-256 del PC copiada.",
                ["pair_mtls_rotate"] = "Cambiar clave del PC",
                ["pair_mtls_rotated"] = "Clave del PC renovada. Aprueba la nueva huella en tus teléfonos.",
                ["pair_mtls_host"] = "Host / IP (IPv4 o IPv6):",
                ["pair_mtls_port"] = "Puerto TLS:",
                ["pair_mtls_name"] = "Nombre (opcional):",
                ["pair_mtls_server_pin"] = "Huella SHA-256 del teléfono / servidor:",
                ["pair_mtls_btn"] = "Probar y emparejar (mTLS)",
                ["pair_mtls_list"] = "Servidores emparejados:",
                ["pair_mtls_err_host"] = "Introduce un host o IP válido.",
                ["pair_mtls_err_pin"] = "Huella SHA-256 inválida (64 dígitos hex).",
                ["pair_mtls_win10_notice"] = "Windows 10 detectado: usando mTLS 1.2 con claves no exportables y pinning SHA-256.",
                ["log_scan_complete"] = "Escaneo completado: encontrados {0} servidor(es)",
                ["log_server_found"] = "  → Servidor: {0}",
                ["log_devices_on_server"] = "{0} dispositivo(s) en {1}",
                ["log_devices_already_connected"] = "Encontrados {0} dispositivo(s) ya conectado(s)",
                ["log_load_connected_error"] = "No se pudieron cargar los dispositivos conectados: {0}",
                ["log_auto_connecting"] = "Auto-conectando {0} favorito(s)...",
                ["log_connected_favorite"] = "Conectado {0} ({1})",
                ["log_connection_failed"] = "Fallo al conectar {0}: {1}",
                ["log_connection_error"] = "Error conectando {0}: {1}",
                ["log_connecting_device"] = "Conectando {0} en {1}...",
                ["log_connection_success"] = "Conectado {0}",
                ["log_connection_general_failed"] = "Conexión fallida",
                ["log_disconnecting"] = "Desconectando {0}...",
                ["log_disconnected_port"] = "Desconectado puerto {0}",
                ["log_disconnect_failed"] = "Desconexión fallida",
                ["log_disconnect_all_done"] = "Desconectados {0} dispositivo(s) ({1})",
                ["log_device_not_found"] = "Dispositivo no encontrado, puede que ya esté desconectado",
                ["log_listing_devices"] = "Listando dispositivos en {0} servidor(es)...",
                ["log_listed_devices"] = "Listados {0} dispositivos en {1} servidor(es)",
                ["log_checking_updates"] = "Buscando actualizaciones...",
                ["log_update_available"] = "Nueva versión disponible: {0}",
                ["log_downloading_update"] = "Descargando actualización...",
                ["log_update_failed"] = "Actualización fallida",
                ["log_latest_version"] = "Tienes la última versión (v{0})",
                ["log_installing_drivers"] = "Instalando drivers...",
                ["log_drivers_installed"] = "Drivers instalados exitosamente",
                ["log_install_drivers_failed"] = "Fallo al instalar drivers",
                ["log_uninstalling_drivers"] = "Desinstalando drivers...",
                ["log_drivers_uninstalled"] = "Drivers desinstalados exitosamente",
                ["log_uninstall_drivers_failed"] = "Fallo al desinstalar drivers",
                ["log_temp_driver_installing"] = "Driver temporal: instalando drivers...",
                ["log_temp_driver_uninstalling"] = "Driver temporal: desinstalando drivers...",

                // UI language rollout (15 languages)
                ["ui_admin_elevate_failed"] = "No se pudo elevar a administrador:\n{0}",
                ["ui_already_running"] = "USBAnywhere ya está en ejecución.\nRevisa la bandeja del sistema.",
                ["ui_serial_prompt"] = "Serial USB ASCII (1-15 alfanumérico, vacío para quitar) para {0}:",
                ["ui_serial_title"] = "Número de serie USB",
                ["ui_serial_invalid"] = "Serial inválido (1-15 ASCII)",
                ["ui_serial_cleared"] = "Número de serie personalizado eliminado para {0}",
                ["ui_serial_set"] = "Número de serie personalizado '{0}' guardado para {1}",
                ["ui_kernel_persist_removed"] = "Eliminado {0} de la persistencia de arranque del kernel",
                ["ui_kernel_persist_pinned"] = "Fijado {0} ({1}) a la persistencia de arranque del kernel",
                ["ui_kernel_unpinned_status"] = "Desfijado del arranque",
                ["ui_kernel_pinned_status"] = "Fijado al arranque del kernel",
                ["ui_kernel_persist_failed"] = "Fallo al actualizar la persistencia del kernel",
                ["ui_attach_retries_stopped"] = "Detenido(s) {0} reintento(s) de conexión del kernel.",
                ["ui_attach_retries_canceled"] = "Cancelados: {0}",
                ["ui_hub_ports_prompt"] = "Puertos USB 2.0, USB 3.0 (total <= 255). Actual: {0},{1}",
                ["ui_hub_ports_title"] = "Puertos Hub Virtual",
                ["ui_hub_ports_updated"] = "Puertos del hub actualizados a {0}/{1} (reinicia para aplicar)",
                ["ui_hub_ports_failed"] = "Error al actualizar puertos",
                ["ui_hub_ports_invalid_format"] = "Formato inválido. Usa 'USB20,USB30' (ej. 30,30).",
                ["ui_hub_ports_invalid_status"] = "Formato de puertos inválido",
                ["ui_diag_exported"] = "Diagnóstico exportado: {0}",
                ["ui_update_check_error"] = "Error al buscar actualizaciones",
                ["btn_diagnostics"] = "🔧 Diagnóstico",
                ["tooltip_diagnostics"] = "Diagnóstico 1-clic de solo lectura y sin datos privados",
                ["tooltip_lang_menu"] = "Elegir entre 15 idiomas",
                ["exp_advanced"] = "Opciones avanzadas y registro",
                ["empty_devices_hint"] = "Haz clic en Escanear para descubrir equipos con dispositivos USB en tu red.",
                ["diag_ready_title"] = "Diagnóstico 1-Clic listo",
                ["diag_ready_summary"] = "Informe enmascarado copiado al portapapeles y guardado en:\n{0}",
                ["diag_open_issue"] = "🌐 Abrir Issue en GitHub",
                ["diag_export_zip"] = "📦 Exportar ZIP completo",
                ["diag_close"] = "Cerrar",
                ["section_drivers_tools"] = "Drivers, red y avanzado",
            },

            ["en"] = new Dictionary<string, string>
            {
                // Window & Title Bar
                ["title_main"] = "USBAnywhere",
                ["subtitle_main"] = "Virtual USB over IP",
                ["tooltip_lang"] = "Switch language: English ↔ system language",
                ["tooltip_theme"] = "Switch theme (Dark/Light)",
                ["tooltip_update"] = "Check for updates",
                ["tooltip_minimize"] = "Minimize to system tray",
                ["tooltip_maximize"] = "Maximize / Restore",
                ["tooltip_close"] = "Close",

                // Buttons
                ["btn_scan"] = "🔍 Scan",
                ["btn_refresh"] = "📋 List",
                ["btn_ssh"] = "🔗 SSH",
                ["btn_vpn"] = "📡 VPN",
                ["btn_pair"] = "🔐 Pair",
                ["btn_update"] = "⬆️ Check for updates",
                ["btn_install_drivers"] = "Install",
                ["btn_uninstall_drivers"] = "Uninstall",

                // Labels
                ["lbl_server"] = "Server:",
                ["lbl_drivers"] = "Drivers: ",

                // TreeView nodes
                ["node_hubs"] = "🖥️ USB Hubs",
                ["node_connected"] = "☑️ Connected Devices",
                ["node_favorites"] = "⭐ Favorites",

                // Status
                ["status_ready"] = "✓ Ready",
                ["status_scanning"] = "Scanning...",
                ["status_listing"] = "Listing devices on",
                ["status_listing_servers"] = "Listing devices on {0} server(s)...",
                ["status_connecting"] = "Connecting",
                ["status_disconnecting"] = "Disconnecting",
                ["status_servers_found"] = "server(s) found",
                ["status_devices_found"] = "device(s)",
                ["status_devices_on_servers"] = "✓ {0} device(s) on {1} server(s)",
                ["status_no_server"] = "No server found in subnet",
                ["status_error"] = "Error",

                // Log
                ["log_title"] = "📋 Activity Log",
                ["log_clear"] = "Clear",
                ["log_connected"] = "Connected",
                ["log_disconnected"] = "Disconnected",
                ["log_scan_start"] = "Scanning network...",
                ["log_scan_found"] = "{0} server(s) found",
                ["log_scan_none"] = "No servers found",
                ["log_error"] = "Error",
                ["log_app_start"] = "Application started",
                ["log_usb_conflict"] = "{0} is running on this PC and may hold on to USB devices. If a device does not connect, close it and try again.",
                ["log_detaching_on_exit"] = "Detaching active USB devices before exit...",
                ["log_mode_lowlatency"] = "🏎️ Low-Latency WSK mode enabled (ideal for SimRacing / Controllers / HID)",
                ["log_mode_zerocopy"] = "⚡ Zero-Copy mode enabled (ideal for Storage / Webcams)",
                ["log_version_compare"] = "Current version: v{0} | Latest: v{1} | Update available: {2}",
                ["log_already_favorite"] = "Device is already in favorites",
                ["log_device_renamed"] = "Device renamed: {0}",
                ["log_connection_lost_detail"] = "Connection lost: {0}/{1}",
                ["log_connection_restored_detail"] = "Connection restored: {0}/{1}",

                // Context menu
                ["menu_connect"] = "▶️ Connect",
                ["menu_disconnect"] = "⏹️ Disconnect",
                ["menu_add_favorite"] = "⭐ Add to Favorites",
                ["menu_remove_favorite"] = "❌ Remove from Favorites",
                ["menu_remove_server"] = "🗑️ Remove server",
                ["menu_properties"] = "📋 Properties",
                ["menu_rename"] = "✏️ Rename",
                ["menu_request_release"] = "📨 Request Release",
                ["status_in_use_by"] = "In use by {0} ({1})",
                ["error_device_busy"] = "{0} is in use on the computer that shares it or by another client. Close the programs using it and try again.",
                ["prompt_in_use_title"] = "Device In Use",
                ["prompt_in_use_request"] = "Device '{0}' ({1}) is currently in use by {2} ({3}).\n\nSend a release request?",
                ["log_release_request_sent"] = "📨 Release request sent for {0} (held by {1}).",
                ["log_release_request_accepted"] = "✅ {0} ({1}) was released by {2}. It is now free.",
                ["log_release_request_declined"] = "⛔ Release request for {0} ({1}) was declined by {2}.",
                ["log_release_request_expired"] = "⌛ Release request for {0} ({1}) expired.",
                ["log_disconnected_by_owner"] = "⛔ The owner of {0} disconnected {1}. Auto-reconnect stopped.",
                ["log_release_not_in_use"] = "ℹ️ Device {0} is not currently marked as in use.",
                ["prompt_release_incoming_title"] = "USB Release Request",
                ["prompt_release_incoming_msg"] = "{0} is asking you to release '{1}' ({2}).\n\nDisconnect and release it now?",
                ["menu_set_serial"] = "🏷️ Custom USB Serial...",
                ["menu_kernel_persist"] = "📌 Kernel Boot Persistence",
                ["menu_stop_attach_retries"] = "🛑 Stop Kernel Attach Retries",
                ["menu_hub_ports"] = "⚙️ Virtual Hub Ports...",
                ["menu_export_diagnostics"] = "🔧 Export Diagnostics...",
                ["btn_export_log"] = "🔧 Export Log",
                ["tooltip_export_log"] = "Export detailed diagnostic ZIP bundle for support",
                ["diag_export_title"] = "Diagnostics Exported",
                ["diag_export_prompt"] = "Diagnostic bundle saved to:\n{0}\n\nThe folder has been opened with the ZIP selected so you can drag-and-drop it into Discord or GitHub.\n\nWould you like to open the GitHub Issues page now?",
                ["diag_export_failed"] = "Failed to export diagnostics: {0}",
                ["menu_attach_mode"] = "🎬 Attach mode",
                ["menu_attach_always"] = "Always (always)",
                ["menu_attach_stream"] = "Only during stream (only-during-stream)",
                ["menu_attach_manual"] = "Manual (manual)",
                ["menu_match_vid_pid"] = "🏷️ Match by VID:PID",
                ["driver_installed"] = "Installed ✓",
                ["driver_not_instantiated"] = "Not instantiated",
                ["driver_not_installed"] = "Not installed",
                ["mode_zerocopy"] = "⚡ Mode: Zero-Copy",
                ["mode_lowlatency"] = "🏎️ Mode: Low-Latency",

                // Update
                ["update_checking"] = "Checking for updates...",
                ["update_available"] = "New version available",
                ["update_current"] = "You have the latest version",
                ["update_download"] = "Download and install",
                ["update_error"] = "Error checking for updates",
                ["update_downloading"] = "Downloading update...",
                ["update_banner_title"] = "New version available: v{0}",
                ["update_btn_now"] = "Update now",
                ["update_btn_postpone"] = "Remind later",
                ["update_btn_skip"] = "Skip this version",
                ["chk_auto_check_updates"] = "Check for updates on startup",
                ["msg_update_title"] = "Update Available",
                ["msg_update_prompt"] = "New version available: v{0}\n\n{1}\n\nDo you want to download and install the update?",

                // Device Properties & Rename Dialogs
                ["props_title"] = "Device Properties",
                ["props_busid"] = "Bus ID",
                ["props_server"] = "Server",
                ["props_desc"] = "Description",
                ["props_vidpid"] = "VID:PID",
                ["props_vendor"] = "Vendor",
                ["props_product"] = "Product",
                ["rename_title"] = "Rename Device",
                ["rename_prompt"] = "Rename device {0}:{1}\n\nNew name:",

                // Dialogs
                ["enter_ip"] = "Enter a server IP",
                ["enter_ip_ssh"] = "Enter the server IP for SSH",
                ["app_already_running"] = "USBAnywhere is already running.\nCheck the system tray.",
                ["app_admin_error"] = "Could not elevate to administrator:\n{0}",

                // SSH Dialog
                ["ssh_title"] = "SSH - Configure USB/IP Server",
                ["ssh_instructions"] = "📋 Instructions for Linux / Raspberry Pi / Armbian:",
                ["ssh_step1"] = "1. Install packages:",
                ["ssh_step2"] = "2. Load kernel module:",
                ["ssh_step3"] = "3. Start service:",
                ["ssh_step4"] = "4. List available USB devices:",
                ["ssh_step5"] = "5. Export device (e.g.: 1-1.4):",
                ["ssh_step6"] = "6. Auto-start (or use the 1-Click Auto-Setup button):",
                ["ssh_user"] = "User:",
                ["ssh_connect"] = "🔗 Connect",
                ["ssh_copy"] = "📋 Copy command",
                ["ssh_copied"] = "✓ Copied!",
                ["ssh_auto_setup"] = "⚡ 1-Click Auto-Setup",
                ["ssh_close"] = "Close",
                ["ssh_invalid_chars"] = "Invalid characters detected in username or IP.",
                ["ssh_security_title"] = "Security Warning",

                // VPN Dialog
                ["vpn_title"] = "VPN / Remote Network",
                ["vpn_status"] = "Network status:",
                ["vpn_checking"] = "Checking...",
                ["vpn_online"] = "Online",
                ["vpn_offline"] = "Offline",
                ["vpn_peers"] = "Peers on network:",
                ["vpn_no_peers"] = "No peers online",
                ["vpn_add_all"] = "Add All",
                ["vpn_connect"] = "Connect",
                ["vpn_info"] = "ℹ️ Connect with your remote servers via Tailscale or ZeroTier",

                // System Tray
                ["tray_scan"] = "Scan network",
                ["tray_disconnect_all"] = "Disconnect All (Ctrl+Alt+D)",
                ["tray_start_minimized"] = "Start minimized to tray",
                ["tray_start_windows"] = "Start with Windows",
                ["tray_notifications"] = "Desktop notifications",
                ["chk_start_minimized"] = "Start minimized to tray",
                ["tray_auto_detach_sleep"] = "Auto-detach on sleep",
                ["chk_auto_detach_sleep"] = "Auto-detach on sleep",
                ["chk_local_api"] = "Local API :13241",
                ["btn_copy_token"] = "📋 Token",
                ["chk_session_isolation"] = "Session isolation",
                ["chk_temp_driver"] = "Temporary driver",
                ["tooltip_temp_driver"] = "Installs the drivers when USBAnywhere starts and uninstalls them on exit (only if this session installed them)",
                ["tray_show"] = "Show USBAnywhere",
                ["tray_exit"] = "Exit",
                ["tray_minimized"] = "Minimized to system tray",
                ["notify_connected"] = "Device connected",
                ["notify_connection_lost"] = "Connection lost",
                ["notify_reconnected"] = "Reconnection successful",

                // Favorites
                ["log_favorite_added"] = "Device added to favorites",
                ["log_favorite_removed"] = "Device removed from favorites",

                // Activity Log Messages
                ["log_tray_init_error"] = "Could not initialize tray icon: {0}",
                ["log_scanning_subnet"] = "Scanning subnet {0}...",
                ["log_paired_success"] = "Paired with {0}",
                ["log_api_token_copied"] = "Local API Bearer token copied to clipboard",
                ["log_attach_mode_updated"] = "Attach mode for {0} -> {1}",
                ["log_match_vid_pid_updated"] = "VID:PID matching for {0} -> {1}",
                ["pair_title"] = "🔐 Pair Server (UA2 / 6-Digit Code)",
                ["pair_ua2_label"] = "UA2 Token (optional, auto-fills all fields):",
                ["pair_host_label"] = "Server Host / IP:",
                ["pair_code_label"] = "Code (6 digits):",
                ["pair_tls_check"] = "Enable TLS 1.3 Tunnel with Certificate Pinning (port 3243)",
                ["pair_btn_cancel"] = "Cancel",
                ["pair_btn_confirm"] = "🔐 Pair",
                ["pair_status_ua2_valid"] = "Valid UA2 token for {0} ({1})",
                ["pair_status_pairing"] = "Pairing...",
                ["pair_status_paired"] = "Paired with {0} (SHA-256: {1}...)",
                ["pair_tab_legacy"] = "UA2 / 6-digit",
                ["pair_tab_mtls"] = "mTLS (Android / Cert)",
                ["pair_mtls_pc_pin"] = "This PC SHA-256 fingerprint:",
                ["pair_mtls_copy"] = "Copy SHA-256",
                ["pair_mtls_copied"] = "PC SHA-256 fingerprint copied.",
                ["pair_mtls_rotate"] = "Rotate PC key",
                ["pair_mtls_rotated"] = "PC key rotated. Approve the new fingerprint on your phones.",
                ["pair_mtls_host"] = "Host / IP (IPv4 or IPv6):",
                ["pair_mtls_port"] = "TLS Port:",
                ["pair_mtls_name"] = "Name (optional):",
                ["pair_mtls_server_pin"] = "Phone / server SHA-256 fingerprint:",
                ["pair_mtls_btn"] = "Test & Pair (mTLS)",
                ["pair_mtls_list"] = "Paired servers:",
                ["pair_mtls_err_host"] = "Enter a valid host or IP address.",
                ["pair_mtls_err_pin"] = "Invalid SHA-256 fingerprint (64 hex digits required).",
                ["pair_mtls_win10_notice"] = "Windows 10 detected: using mTLS 1.2 with non-exportable keys and SHA-256 pinning.",
                ["log_scan_complete"] = "Scan complete: found {0} server(s)",
                ["log_server_found"] = "  → Server: {0}",
                ["log_devices_on_server"] = "{0} device(s) on {1}",
                ["log_devices_already_connected"] = "Found {0} device(s) already connected",
                ["log_load_connected_error"] = "Could not load connected devices: {0}",
                ["log_auto_connecting"] = "Auto-connecting {0} favorite(s)...",
                ["log_connected_favorite"] = "Connected {0} ({1})",
                ["log_connection_failed"] = "Failed to connect {0}: {1}",
                ["log_connection_error"] = "Error connecting {0}: {1}",
                ["log_connecting_device"] = "Connecting {0} on {1}...",
                ["log_connection_success"] = "Connected {0}",
                ["log_connection_general_failed"] = "Connection failed",
                ["log_disconnecting"] = "Disconnecting {0}...",
                ["log_disconnected_port"] = "Disconnected port {0}",
                ["log_disconnect_failed"] = "Disconnect failed",
                ["log_disconnect_all_done"] = "Disconnected {0} device(s) ({1})",
                ["log_device_not_found"] = "Device not found, may already be disconnected",
                ["log_listing_devices"] = "Listing devices on {0} server(s)...",
                ["log_listed_devices"] = "Listed {0} devices on {1} server(s)",
                ["log_checking_updates"] = "Checking for updates...",
                ["log_update_available"] = "New version available: {0}",
                ["log_downloading_update"] = "Downloading update...",
                ["log_update_failed"] = "Update failed",
                ["log_latest_version"] = "You have the latest version (v{0})",
                ["log_installing_drivers"] = "Installing drivers...",
                ["log_drivers_installed"] = "Drivers installed successfully",
                ["log_install_drivers_failed"] = "Failed to install drivers",
                ["log_uninstalling_drivers"] = "Uninstalling drivers...",
                ["log_drivers_uninstalled"] = "Drivers uninstalled successfully",
                ["log_uninstall_drivers_failed"] = "Failed to uninstall drivers",
                ["log_temp_driver_installing"] = "Temporary driver: installing drivers...",
                ["log_temp_driver_uninstalling"] = "Temporary driver: uninstalling drivers...",

                // UI language rollout (15 languages)
                ["ui_admin_elevate_failed"] = "Could not elevate to administrator:\n{0}",
                ["ui_already_running"] = "USBAnywhere is already running.\nCheck the system tray.",
                ["ui_serial_prompt"] = "ASCII USB Serial (1-15 alphanumeric, blank to clear) for {0}:",
                ["ui_serial_title"] = "Custom USB Serial",
                ["ui_serial_invalid"] = "Invalid serial (1-15 ASCII)",
                ["ui_serial_cleared"] = "Cleared custom serial for {0}",
                ["ui_serial_set"] = "Set custom serial '{0}' for {1}",
                ["ui_kernel_persist_removed"] = "Removed {0} from kernel boot persistence",
                ["ui_kernel_persist_pinned"] = "Pinned {0} ({1}) to kernel boot persistence",
                ["ui_kernel_unpinned_status"] = "Unpinned from boot",
                ["ui_kernel_pinned_status"] = "Pinned to kernel boot",
                ["ui_kernel_persist_failed"] = "Kernel persistence update failed",
                ["ui_attach_retries_stopped"] = "Stopped {0} pending kernel attach attempt(s).",
                ["ui_attach_retries_canceled"] = "Canceled: {0}",
                ["ui_hub_ports_prompt"] = "USB 2.0, USB 3.0 port counts (total <= 255). Current: {0},{1}",
                ["ui_hub_ports_title"] = "Virtual Hub Ports",
                ["ui_hub_ports_updated"] = "Hub ports updated to {0}/{1} (reboot to apply)",
                ["ui_hub_ports_failed"] = "Failed to update hub ports",
                ["ui_hub_ports_invalid_format"] = "Invalid format. Use 'USB20,USB30' (e.g. 30,30).",
                ["ui_hub_ports_invalid_status"] = "Invalid port format",
                ["ui_diag_exported"] = "Diagnostics exported: {0}",
                ["ui_update_check_error"] = "Error checking updates",
                ["btn_diagnostics"] = "🔧 Diagnostics",
                ["tooltip_diagnostics"] = "1-click read-only privacy-safe diagnostics",
                ["tooltip_lang_menu"] = "Choose from 15 languages",
                ["exp_advanced"] = "Advanced & Activity Log",
                ["empty_devices_hint"] = "Click Scan to discover computers sharing USB devices on your network.",
                ["diag_ready_title"] = "1-Click Diagnostics Ready",
                ["diag_ready_summary"] = "Masked report copied to clipboard and saved to:\n{0}",
                ["diag_open_issue"] = "🌐 Open GitHub Issue",
                ["diag_export_zip"] = "📦 Export Full ZIP",
                ["diag_close"] = "Close",
                ["section_drivers_tools"] = "Drivers, Network & Advanced",
            }
        };

        AddExtraLanguages(_translations);
    }

    /// <summary>
    /// Maps any culture name (e.g. "pt-BR", "zh_Hans", "AR") to a supported language code, or "" if unsupported.
    /// </summary>
    public static string NormalizeLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return string.Empty;
        string lang = language.Trim().Replace('_', '-');
        foreach (var supported in SupportedLanguages)
        {
            if (string.Equals(supported, lang, StringComparison.OrdinalIgnoreCase)) return supported;
        }
        string primary = lang.Split('-')[0].ToLowerInvariant();
        if (primary == "zh") return "zh-CN";
        if (primary == "in") return "id"; // legacy ISO code for Indonesian
        foreach (var supported in SupportedLanguages)
        {
            if (supported == primary) return supported;
        }
        return string.Empty;
    }

    /// <summary>Operating system UI language mapped to a supported language (English if unsupported).</summary>
    public static string DetectSystemLanguage()
    {
        string lang = NormalizeLanguage(System.Globalization.CultureInfo.CurrentUICulture.Name);
        return lang.Length > 0 ? lang : "en";
    }

    /// <summary>Saved language if supported, otherwise the system language.</summary>
    public static string ResolveLanguage(string? saved)
    {
        string lang = NormalizeLanguage(saved);
        return lang.Length > 0 ? lang : DetectSystemLanguage();
    }

    public static bool IsSystemEnglish() =>
        string.Equals(DetectSystemLanguage(), "en", StringComparison.OrdinalIgnoreCase);

    public static readonly (string Code, string NativeName)[] LanguageMenuItems =
    [
        ("en", "English"),
        ("es", "Español"),
        ("zh-CN", "简体中文"),
        ("ja", "日本語"),
        ("ko", "한국어"),
        ("de", "Deutsch"),
        ("fr", "Français"),
        ("pt", "Português"),
        ("hi", "हिन्दी"),
        ("ar", "العربية"),
        ("ru", "Русский"),
        ("it", "Italiano"),
        ("id", "Bahasa Indonesia"),
        ("tr", "Türkçe"),
        ("pl", "Polski")
    ];

    /// <summary>Language button: switches between English and the system language.</summary>
    public static string ToggleLanguage(string current)
    {
        return current == "en" ? DetectSystemLanguage() : "en";
    }

    public static bool IsRightToLeft(string language) =>
        string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);

#if WINDOWS
    public static System.Windows.FlowDirection GetFlowDirection(string language) =>
        IsRightToLeft(language) ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;
#endif

    public static string GetLanguageBadge(string language) =>
        "🌐 " + (string.IsNullOrEmpty(language) ? "EN" : language.Split('-')[0].ToUpperInvariant());

    /// <summary>Translation table of one language (null if unsupported). Used by coverage tests.</summary>
    public IReadOnlyDictionary<string, string>? GetLanguageTable(string language) =>
        _translations.TryGetValue(language, out var dict) ? dict : null;

    public string GetText(string key, string language = "es")
    {
        if (_translations.TryGetValue(language, out var dict) && dict.TryGetValue(key, out var text))
        {
            return text;
        }
        if (_translations.TryGetValue("en", out var enDict) && enDict.TryGetValue(key, out var enText))
        {
            return enText;
        }
        return key;
    }

    public string GetText(string key, string language, params object[] args)
    {
        var text = GetText(key, language);
        if (args == null || args.Length == 0) return text;
        try
        {
            return string.Format(text, args);
        }
        catch (FormatException)
        {
            return text;
        }
    }
}
