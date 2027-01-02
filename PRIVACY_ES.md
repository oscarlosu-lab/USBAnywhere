# Política de privacidad — USBAnywhere

🌐 **Idioma / Language:** [English](PRIVACY.md) | **Español**

**Última actualización:** 2 de enero de 2027

Esta política cubre el cliente de USBAnywhere para Windows (el paquete `OscarLosu.USBAnywhere`) y para Linux. También cubre los servidores de USBAnywhere para Windows, Linux, macOS y Android a los que se conecta el cliente. Cuando unas versiones se comportan de forma distinta a otras, el texto lo indica.

## Resumen

- No hay cuentas, publicidad, analíticas ni telemetría. El desarrollador no tiene ningún servidor que reciba tus datos.
- El tráfico USB va directamente entre tu cliente y el servidor USB/IP que elijas. No pasa por el desarrollador.
- La conexión USB/IP normal **no está cifrada**. Úsala solo en una red de confianza o a través de una VPN.
- Con los ajustes iniciales, otros equipos de tu red pueden pedir a un servidor cualquiera de sus dispositivos USB. La sección 6 explica cómo restringirlo.
- Los ajustes y los registros se quedan en tus propios dispositivos.
- Las aplicaciones se conectan a GitHub para buscar actualizaciones y descargarlas.

## 1. Datos a los que acceden o que transmiten las aplicaciones

### Información de los dispositivos USB
Para mostrar y conectar dispositivos, el cliente y el servidor intercambian: número de bus y puerto, identificadores de fabricante y producto, nombre del dispositivo y del fabricante, clase de dispositivo, velocidad, interfaces y los demás descriptores USB estándar, que pueden incluir el **número de serie**.

### Contenido USB
Mientras un dispositivo está conectado, todo lo que envía o recibe viaja entre el servidor y el cliente. Según el dispositivo, pueden ser pulsaciones de teclas, archivos, audio, imágenes de cámara, trabajos de impresión o comunicaciones de una llave de seguridad. USBAnywhere solo reenvía ese contenido. No lo analiza, no lo guarda, no lo escribe en sus registros ni lo envía a ningún otro sitio.

### Nombre del equipo y dirección de red
- El cliente envía el **nombre de tu equipo** al servidor al emparejar, al conectar o mantener un dispositivo y al pedir uno que otra persona está usando. El servidor y sus demás usuarios pueden verlo, para saber quién usa cada dispositivo.
- El cliente y el servidor ven la dirección IP del otro, como en cualquier conexión de red.
- Un servidor responde con su nombre a los mensajes de búsqueda de la red local. El servidor de Android responde con el modelo del teléfono. Los servidores de Linux, macOS y Android también pueden anunciarse por mDNS.

## 2. Conexiones de red

| Destino | Cuándo | Qué se envía |
|---|---|---|
| Tu servidor USB/IP, TCP 3240 | Al ver y usar dispositivos | Información y contenido de los dispositivos USB |
| Tu servidor, TCP 3241 | Al emparejar, compartir y liberar dispositivos | Órdenes, identificadores de dispositivo, nombre del equipo y, si el servidor la usa, su clave de acceso |
| Tu servidor, TCP 3243 | En conexiones cifradas, si están activadas | El mismo tráfico USB, dentro de TLS |
| Tu red local, UDP 3241 y TCP 3240/3241 | Al buscar servidores. De forma predeterminada, también al abrir la aplicación | Un mensaje de búsqueda e intentos de conexión a direcciones locales |
| `api.github.com` | Al buscar actualizaciones | Nombre y versión de la aplicación. GitHub también ve tu dirección IP |
| `github.com` y los servidores de descarga de GitHub | Al descargar una actualización que has aceptado | Una petición de descarga normal |
| `raw.githubusercontent.com` | Al preparar un servidor Linux | El servidor Linux descarga los archivos de instalación. Consulta la sección 3 |

El cliente también puede leer la lista de equipos de Tailscale, ZeroTier o WireGuard ejecutando esos programas en tu propio equipo, para sugerir servidores. No envía esa lista a ningún sitio.

**Terceros.** El desarrollador no utiliza encargados del tratamiento de datos para las aplicaciones. GitHub ofrece las descargas, las actualizaciones, la web del proyecto y el gestor de incidencias, y trata los datos que recibe según la [declaración de privacidad de GitHub](https://docs.github.com/es/site-policy/privacy-policies/github-general-privacy-statement). La web muestra la miniatura de un vídeo que tu navegador carga desde YouTube (Google). Si usas una VPN, se aplica la política de su proveedor.

## 3. SSH y preparación de servidores

La ventana **SSH** ayuda a preparar un servidor Linux. Es opcional y solo actúa cuando pulsas sus botones.

- Abre el programa `ssh` de Windows en un terminal, con el usuario y la dirección que has escrito. Las contraseñas o claves se introducen en ese terminal. USBAnywhere no las ve, no las pide y no las guarda. El propio programa `ssh` puede recordar el servidor en su archivo `known_hosts`.
- La **configuración automática** se conecta a ese servidor, descarga `install-server.sh` del repositorio de este proyecto en GitHub y lo ejecuta allí con permisos de administrador (`sudo`).
- Ese script instala los paquetes USB/IP de la propia distribución Linux del servidor, añade la herramienta `usbanywhere-ctl`, crea servicios del sistema y reglas de dispositivos, y guarda sus ajustes en `/etc/usbanywhere`.

Puedes leer antes [el script](scripts/install-server.sh), o copiar la orden y ejecutarla por tu cuenta.

## 4. Qué se guarda, dónde y durante cuánto tiempo

| Datos | Ubicación | Se conservan |
|---|---|---|
| Ajustes del cliente: idioma, opciones, último servidor y rango de red, favoritos (dirección del servidor, nombre, identificadores y número de serie del dispositivo), nombres personalizados, servidores emparejados y sus claves de acceso | Windows: `%AppData%\USBAnywhere\config.json`. Portátil: carpeta `data` junto a la aplicación. Linux: `~/.config/usbanywhere/config.json` | Hasta que los borres |
| Registros del cliente (Windows): eventos, errores, direcciones de servidores, nombres e identificadores de dispositivos | `%AppData%\USBAnywhere\logs` | Los archivos de más de 7 días se borran al abrir la aplicación |
| Identidad de emparejamiento con teléfonos (4.x) | Clave privada en el almacén de claves de Windows de tu usuario, marcada como no exportable. Certificado en `%AppData%\USBAnywhere` | Hasta que la borres |
| Dispositivos configurados para reconectarse sin la aplicación | Ajustes del controlador USB/IP de Windows | Hasta que desactives esa opción |
| Ajustes del servidor de Windows: dispositivos compartidos, nombres personalizados, direcciones permitidas, PIN, clave de acceso | `%AppData%\USBAnywhere-Server\data\settings.json`. Portátil: carpeta `data` junto a la aplicación | Hasta que los borres |
| Registros del servidor de Windows | `%AppData%\USBAnywhere-Server\logs`. Portátil: carpeta `logs` junto a la aplicación | Los archivos de más de 7 días se borran al abrir la aplicación |
| Ajustes del servidor Linux y registros del servicio | `/etc/usbanywhere` y el registro del sistema | Los ajustes, hasta que los borres. Los registros, según la configuración de tu sistema |
| Ajustes del servidor de macOS | Preferencias de la aplicación | Hasta que los borres |
| Ajustes de Android, equipos emparejados e historial de dispositivos | Almacenamiento privado de la aplicación, excluido de la copia de seguridad de Android en la nube. Una transferencia directa a un teléfono nuevo puede copiarlo | Hasta que borres los datos de la aplicación o la desinstales |

Los archivos de ajustes **no están cifrados**. Los protegen los permisos de tu cuenta de usuario, así que no los compartas: pueden contener claves de acceso.

### Informes de diagnóstico
Los informes de diagnóstico se crean solo cuando los pides y se guardan en tu dispositivo. **No se envía nada automáticamente.** En la versión 4.x se ocultan los datos privados más comunes, como carpetas de usuario, direcciones IP privadas, claves de acceso, correos electrónicos y direcciones MAC. Ese ocultado es automático y no puede reconocerlo todo, por ejemplo nombres de dispositivos o direcciones públicas. **Las versiones 3.6.6 y anteriores no ocultan nada en el informe.** Revísalo siempre antes de compartirlo.

Si decides abrir una incidencia en GitHub, tu navegador abre un formulario. En las aplicaciones de Windows de la versión 4.x, ese formulario puede contener ya parte del informe con los datos ocultados, que GitHub recibe al abrirse. Lo que publiques allí es público.

### Cómo borrar tus datos
1. Para quitar un solo servidor o dispositivo, borra su emparejamiento o favorito en la aplicación.
2. Para quitarlo todo de Windows, desinstala la aplicación y borra después las carpetas `%AppData%\USBAnywhere` y `%AppData%\USBAnywhere-Server`. Si usas una versión portátil, borra su carpeta. Al desinstalar el cliente no se borra su carpeta, para que una reinstalación conserve tus ajustes. La clave de emparejamiento permanece en el almacén de claves de Windows, y Windows puede conservar los controladores USB.
3. En Linux, borra `~/.config/usbanywhere` en el cliente y `/etc/usbanywhere` en el servidor.
4. En Android, borra los datos de la aplicación o desinstálala.
5. Borra los informes de diagnóstico que hayas guardado.

El desarrollador no tiene ninguna copia de estos datos, así que no hay nada que solicitar o borrar por su parte, salvo lo que publiques en el gestor de incidencias.

## 5. Actualizaciones y telemetría

- **Telemetría:** ninguna. Las aplicaciones no envían estadísticas de uso, informes de errores ni identificadores únicos.
- **Búsqueda de actualizaciones en la versión 4.x:** la aplicación pregunta a GitHub por la última versión al abrirse y mientras sigue abierta, como máximo una vez cada 12 horas. Está **activada de forma predeterminada**. Puedes desactivarla con la opción de búsqueda automática de actualizaciones. En el cliente de Windows está en el menú del icono del área de notificación.
- **Búsqueda de actualizaciones en la versión 3.6.6:** solo cuando pulsas el botón de actualizar.
- **Instalación:** una actualización se descarga e instala solo si la aceptas. El cliente de Windows descarga únicamente desde GitHub por HTTPS y compara el archivo con el valor SHA-256 publicado antes de usarlo.

## 6. Cifrado, autenticación y control de acceso

- **Conexión normal (puertos 3240 y 3241): sin cifrado.** El protocolo USB/IP no tiene cifrado ni inicio de sesión propios. Cualquiera que pueda observar esa red puede leer el tráfico, incluidas las claves de acceso.
- **Conexión cifrada (puerto 3243):** TLS opcional. En el servidor de Windows tienes que activarlo. El cliente comprueba el certificado del servidor con la huella recibida al emparejar.
- **Emparejamiento seguro con teléfonos Android (4.x):** ambas partes se identifican con su propio certificado (TLS mutuo) y el teléfono acepta solo los equipos que hayas aprobado.
- **Acceso inicial:** un servidor nuevo no tiene clave de acceso ni lista de direcciones permitidas. Cualquier equipo que pueda llegar a él puede ver sus dispositivos USB y pedir usarlos, **incluidos los que todavía no has compartido**. En Android, el sistema te sigue pidiendo permiso antes de que la aplicación abra un dispositivo.
- **Cómo restringir el acceso:** en el servidor de Windows puedes activar la opción de mostrar solo los dispositivos compartidos expresamente, limitar el acceso a una lista de direcciones o emparejar equipos con un código de 6 cifras. El emparejamiento crea una clave de acceso que el servidor exige desde entonces para las órdenes de control. El servidor Linux tiene opciones equivalentes para los dispositivos compartidos y las claves. La clave no protege los dispositivos que ya están compartidos en el puerto 3240.
- **Cortafuegos:** las reglas que crea el servidor de Windows se aplican a redes privadas y de dominio, no a las marcadas como públicas.
- **API local (desactivada de forma predeterminada):** si la activas, otros programas del mismo equipo pueden controlar el cliente a través de `127.0.0.1` con una clave que crea la aplicación. No es accesible desde la red.

**No abras los puertos 3240 ni 3241 a Internet.** Para conectarte desde fuera de tu red, usa una VPN como Tailscale, ZeroTier o WireGuard.

## 7. Dispositivos sensibles

Compartir un dispositivo da al otro equipo el mismo control que si estuviera enchufado allí. Ten especial cuidado con:

- **Llaves de seguridad y tarjetas inteligentes:** el otro equipo puede enviarles peticiones mientras están conectadas.
- **Cámaras y micrófonos:** el otro equipo puede recibir imagen y sonido. Pide permiso a las personas que puedan ser grabadas.
- **Unidades de almacenamiento:** el otro equipo puede leer, cambiar o borrar todos los archivos que la unidad permita.
- **Teclados:** todo lo que se escribe, incluidas las contraseñas, viaja por la red.
- **Teléfonos y dispositivos médicos o personales:** pueden guardar información privada tuya o de otras personas.

USBAnywhere no reconoce qué contenido es sensible ni bloquea estos dispositivos por ti. Comparte solo lo necesario, deja de compartir cuando termines y usa TLS o una VPN.

## 8. Tus opciones y tu consentimiento

- En el servidor puedes compartir los dispositivos tú. Con los ajustes iniciales, un cliente de tu red también puede pedir un dispositivo que no hayas compartido. Para evitarlo, usa las opciones de la sección 6.
- En el cliente, un dispositivo se conecta cuando lo conectas tú, o automáticamente si lo guardaste como favorito. Quita el favorito para que deje de hacerlo.
- El cliente busca servidores en la red local al abrirse. La aplicación no tiene un interruptor para esto. Para desactivarlo, cierra la aplicación y pon `AutoScanOnStart` en `false` en `config.json`.
- En la versión 4.x, la búsqueda automática de actualizaciones está activada de forma predeterminada y puedes desactivarla.
- La preparación por SSH, TLS, el emparejamiento, la API local y los informes de diagnóstico se usan solo si tú los eliges.
- En Android, el sistema te pide permiso antes de que la aplicación pueda abrir un dispositivo USB. El permiso de cámara existe porque Android lo exige para abrir cámaras USB. La aplicación no usa la cámara del teléfono.

Si compartes dispositivos de otras personas o con datos suyos, eres responsable de tener su permiso.

## 9. Cambios y contacto

Los cambios de esta política se publican en esta página con una fecha nueva, y las [versiones anteriores](https://github.com/oscarlosu-lab/USBAnywhere/commits/main/PRIVACY_ES.md) siguen disponibles.

USBAnywhere está desarrollado por OscarLosu (SnakeFoxu). Para preguntas, abre una [incidencia](https://github.com/oscarlosu-lab/USBAnywhere/issues), que es pública, y no incluyas datos privados. Para avisar en privado de un problema de seguridad o privacidad, usa un [aviso de seguridad](https://github.com/oscarlosu-lab/USBAnywhere/security/advisories/new).
