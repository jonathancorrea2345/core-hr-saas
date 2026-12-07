# Tasks

## 1. Base y sesión

- [x] 1.1 Crear `tests/CoreHr.E2E.Tests` en la solución, omitido sin `E2E_BASE_URL`, y verificar que `dotnet test` pasa con la aplicación apagada
- [x] 1.2 Recorrido de sesión; verificar que pasa contra Compose y documentar en el README cómo instalar Chromium y ejecutar la suite

## 2. Recorridos

- [ ] 2.1 Invitación y aceptación leyendo el correo en Mailpit; verificar que pasa dos veces seguidas
- [ ] 2.2 Departamentos y cargos con la cuenta HR invitada; verificar que pasa dos veces seguidas
- [ ] 2.3 Desborde a 390 px en las pantallas recorridas; verificar que falla si se vuelve a fijar en `30rem` el ancho del campo de renombrar y pasa al restaurarlo

## 3. Integración continua

- [ ] 3.1 Agregar el job `e2e` con capturas y registros al fallar; verificar que pasa en GitHub Actions
- [ ] 3.2 Anotar la suite y sus límites en `docs/design.md`; verificar con `npx openspec validate --all`
