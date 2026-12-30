# Parches experimentales del kernel `usbip-host` para Raspberry Pi (`dwc_otg` / `dwc2` + DualSense)

[🇬🇧 English](README.md) | **🇪🇸 Español**

**Créditos y atribución:** Parches de diagnóstico aportados por [@Fumanchooo](https://github.com/Fumanchooo) en [USBAnywhere#9](https://github.com/oscarlosu-lab/USBAnywhere/issues/9), probados en Raspberry Pi Zero 2 W (`6.18.60+rpt-rpi-v8`, ARM64) con Sony DualSense (`054c:0ce6`, firmware `0x0110002a`).

## Parches incluidos

1. **`01-packet-count.patch`** (`drivers/usb/usbip/stub_rx.c`)
   - Restaura `number_of_packets = np` (y `0` para URBs scatter/gather no ISO) inmediatamente después de `usbip_pack_pdu()` para que las cabeceras entrantes de Windows con `number_of_packets = -1` no sobrescriban el conteo de paquetes ni provoquen un Oops del kernel en `stub_send_ret_submit`.
2. **`02-iso-interval.patch`** (`drivers/usb/usbip/stub_rx.c`)
   - Convierte `bInterval` (1..16) de endpoints isócronos de alta velocidad a microframes `1U << (bInterval - 1)` antes de enviarlo a `dwc_otg` / `dwc2`, evitando audio acelerado o entrecortado en el altavoz del DualSense en Pi Zero 2 W.
3. **`03-iso-in-length.patch`** (`drivers/usb/usbip/stub_tx.c`)
   - Valida cada descriptor de trama ISO IN frente a los límites del búfer y suma `actual_length` en `urb->actual_length` antes de construir el PDU de respuesta, evitando bucles de reconexión del micrófono del DualSense en `dwc2`.
4. **`04-clear-short-not-ok.patch`** (`drivers/usb/usbip/stub_rx.c`)
   - Restringe `URB_SHORT_NOT_OK` en `masking_bogus_flags()` a endpoints Bulk e Interrupt IN para que las transferencias Control IN con longitud variable no fallen con `-EREMOTEIO` (`-121`).

## Uso manual / script auxiliar (Raspberry Pi)

> [!CAUTION]
> Estos parches de diagnóstico están dirigidos al módulo del kernel `usbip-host` de Raspberry Pi (commit base `0b41724521c9adf5399409d02aece6c1df0a4432` / Linux 6.18). Compilar módulos fuera del árbol requiere `linux-headers-$(uname -r)` y el código fuente coincidente para `drivers/usb/usbip/`.

Ejecuta el script de compilación opcional en la Raspberry Pi apuntando a un árbol de código fuente del kernel coincidente (`KERNEL_SRC`):

```bash
chmod +x build-patched-usbip-host.sh
KERNEL_SRC=/path/to/rpi-linux ./build-patched-usbip-host.sh
# Carga temporal de prueba sin modificar los módulos en disco (al reiniciar se restaura el original):
sudo rmmod usbip-host 2>/dev/null || true
sudo insmod /tmp/usbip-host-patched/usbip-host.ko
```
