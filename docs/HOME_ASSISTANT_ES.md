# Guía de Automatización con Home Assistant, Stream Deck y MCP

[🇬🇧 English](HOME_ASSISTANT.md) | **🇪🇸 Español**

USBAnywhere expone dos interfaces locales de automatización sin requerir servicios en la nube:

1. **API REST de control local en loopback** (`127.0.0.1:13241`) en el cliente de Windows.
2. **Servidor MCP por stdio** (`scripts/usbanywhere-mcp.py`) para asistentes y scripts locales.

## 1. API de control local del cliente Windows

Habilita `LocalApiEnabled` y configura `LocalApiToken` en la configuración del cliente (`127.0.0.1:13241`). Cuando `LocalApiToken` está definido, incluye `Authorization: Bearer <token>` en cada petición.

| Método | Ruta | Descripción |
|---|---|---|
| `GET` | `/api/v1/status` | Estado del driver, número de dispositivos conectados, favoritos y estado de streaming |
| `GET` | `/api/v1/doctor` | Comprobación general de salud en JSON (`healthy`, `driverInstalled`, `autoDetachOnSleep`) |
| `GET` | `/api/v1/connected` | Lista los puertos USB/IP conectados actualmente |
| `GET` | `/api/v1/favorites` | Lista los dispositivos favoritos guardados y `attachMode` |
| `POST` | `/api/v1/connect` | Cuerpo: `{"serverIp":"203.0.113.10","busId":"1-2","mode":"low-latency"}` |
| `POST` | `/api/v1/detach` | Cuerpo: `{"port":0}` o `{"all":true}` |
| `POST` | `/api/v1/stream` | Cuerpo: `{"active":true,"provider":"apollo"}` |

### Ejemplo de `configuration.yaml` en Home Assistant

```yaml
rest_command:
  usbanywhere_attach_simwheel:
    url: "http://127.0.0.1:13241/api/v1/connect"
    method: POST
    headers:
      Authorization: !secret usbanywhere_api_bearer
      Content-Type: "application/json"
    payload: '{"serverIp":"203.0.113.10","busId":"1-2","mode":"low-latency"}'

  usbanywhere_detach_all:
    url: "http://127.0.0.1:13241/api/v1/detach"
    method: POST
    headers:
      Authorization: !secret usbanywhere_api_bearer
      Content-Type: "application/json"
    payload: '{"all":true}'

sensor:
  - platform: rest
    name: USBAnywhere Status
    resource: "http://127.0.0.1:13241/api/v1/status"
    headers:
      Authorization: !secret usbanywhere_api_bearer
    value_template: "{{ value_json.connectedCount }}"
    json_attributes:
      - driverInstalled
      - streamActive
      - streamProvider
```

## 2. Proveedores de streaming compatibles

Tanto el cliente de Windows (`StreamingSessionMonitor`) como la app de Android TV (`SunshineHandoffServer`, puerto `3242`) reconocen:
- `sunshine`
- `apollo`
- `vibepollo`
- `vibeshine`
- `parsec`
- `steam_remote_play`

Configura `AttachMode = "only-during-stream"` en los favoritos que deban conectarse automáticamente al iniciar un stream y desconectarse al finalizarlo.

## 3. Servidor MCP (`usbanywhere-mcp.py`)

```json
{
  "mcpServers": {
    "usbanywhere": {
      "command": "python3",
      "args": ["/usr/local/bin/usbanywhere-mcp.py"]
    }
  }
}
```
