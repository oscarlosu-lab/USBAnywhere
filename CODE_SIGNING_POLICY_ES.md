# Política de Firma de Código (Code Signing)

[🇬🇧 English](CODE_SIGNING_POLICY.md) | **🇪🇸 Español**

Este documento describe la política de firma de código de **USBAnywhere**, especificando cómo se compilan, firman y verifican criptográficamente los binarios oficiales de cada release.

## Agradecimiento a SignPath Foundation
* **Firma de código gratuita proporcionada por [SignPath.io](https://signpath.io/)**
* **Certificado emitido por [SignPath Foundation](https://signpath.org/)**

Los binarios oficiales para Windows se firman mediante el servicio de firma de código de código abierto de SignPath Foundation. Las claves privadas se gestionan de forma segura en el módulo de seguridad hardware (HSM) en la nube de SignPath, garantizando que nunca queden expuestas y que las firmas estén regidas por políticas automatizadas de CI/CD.

---

## Alcance y artefactos firmados
Esta política se aplica a los artefactos oficiales de producción distribuidos mediante GitHub Releases y canales oficiales de descarga:

| Patrón del artefacto | Formato | Plataforma destino | Descripción |
|---|---|---|---|
| `USBAnywhere_Setup_v*.exe` | Instalador Inno Setup | Windows x64 | Instalador de escritorio del cliente USBAnywhere |
| `USBAnywhere.exe` | Ejecutable PE32+ | Windows x64 / ARM64 | Binario independiente del cliente |
| `USBAnywhere-Server_Setup_v*.exe` | Instalador Inno Setup | Windows x64 | Instalador de escritorio de USBAnywhere Server |
| `USBAnywhere-Server.exe` | Ejecutable PE32+ | Windows x64 | Binario independiente del servidor |

---

## Roles del equipo y gobernanza de seguridad
En cumplimiento con los requisitos de seguridad de SignPath Foundation:

* **Propietario del proyecto y responsable de lanzamientos**:
  * Oscar Losu ([@oscarlosu-lab](https://github.com/oscarlosu-lab))
* **Seguridad de cuentas y autenticación multifactor (MFA)**:
  * Todos los mantenedores con permisos de commit, release o administración tienen activada estrictamente la autenticación multifactor (MFA/2FA) en GitHub.
  * El acceso a la organización de SignPath y a los tokens de API está restringido exclusivamente a mantenedores autenticados con MFA.

---

## Procedencia de compilación y lanzamientos
1. **Transparencia del código fuente**: Todo el código se desarrolla en abierto en repositorios públicos bajo la licencia **GNU General Public License v3.0 (GPL-3.0)** aprobada por OSI.
2. **Compilaciones automatizadas de confianza**: Los binarios se compilan exclusivamente mediante flujos de trabajo controlados por versiones en GitHub Actions (`.github/workflows/sign-release.yml` y `Publish-Release.ps1`). Nunca se envían a firma oficial compilaciones locales ad-hoc o no confiables.
3. **Reproducibilidad y trazabilidad**: Cada binario firmado es trazable directamente a un commit y etiqueta de release (`v*`) en el repositorio oficial.
4. **Verificación de integridad binaria**: Las DLL auxiliares y herramientas nativas se verifican mediante hashes SHA-256 y compuertas de integridad fail-closed.

---

## Declaración de privacidad
*Este programa no transferirá ninguna información a otros sistemas en red salvo que el usuario o la persona que lo instala u opera lo solicite explícitamente.*

---

## Verificación
Los usuarios finales y administradores de sistemas pueden verificar la autenticidad de cualquier binario oficial de USBAnywhere en Windows:
1. Haz clic derecho sobre el archivo `.exe` y selecciona **Propiedades**.
2. Ve a la pestaña **Firmas digitales**.
3. Selecciona la firma y haz clic en **Detalles**.
4. Confirma que la firma es válida, incluye sello de tiempo RFC 3161 oficial y enlaza con la autoridad raíz de confianza **SignPath Foundation**.
