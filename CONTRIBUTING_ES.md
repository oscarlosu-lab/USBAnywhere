# Contribuir a USBAnywhere

[🇬🇧 English](CONTRIBUTING.md) | **🇪🇸 Español**

¡Gracias por ayudar a mejorar **USBAnywhere**!

## Antes de empezar
- Revisa los issues y pull requests existentes para evitar duplicar esfuerzos.
- Las vulnerabilidades de seguridad **no** deben abrirse como issues públicos — utiliza **GitHub Security Advisories** (consulta [SECURITY_ES.md](SECURITY_ES.md)).

## Desarrollo y verificación
1. Haz un fork del repositorio y crea una rama específica desde `main`.
2. Mantén los cambios mínimos, limpios y bien probados.
3. Verifica que la suite de pruebas completa pase en local antes de abrir un Pull Request:
   ```powershell
   dotnet test USBAnywhere.sln
   ```
4. Nunca incluyas rutas locales, credenciales, tokens ni datos personales en los commits.

## Lista de verificación del Pull Request
- Descripción clara del problema y la solución.
- Pruebas unitarias añadidas o actualizadas para nuevo comportamiento o correcciones.
- Cero regresiones en las pruebas existentes.
