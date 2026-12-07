# Design

## Context

Ver `proposal.md`. Compose publica la web en `https://localhost:7255` con un certificado autofirmado y Mailpit en `http://127.0.0.1:8025`. La carga demo crea `admin@andina.example` (Company Admin), pero ninguna cuenta HR. La cuenta se bloquea 5 minutos tras 5 intentos fallidos.

## Goals / Non-Goals

**Goals:**
- Que la suite se pueda repetir sobre la misma base sin limpiarla.
- Que `dotnet test` siga funcionando con la aplicación apagada.

**Non-Goals:**
- Comparar capturas de pantalla, probar varios navegadores o medir rendimiento.

## Decisions

- **Contra Compose**, no levantando los servicios desde las pruebas: menos infraestructura propia y se prueba lo mismo que se usa en local.
- **Omisión sin dirección configurada**: las pruebas se ejecutan solo si la variable `E2E_BASE_URL` está definida; si no, aparecen como omitidas. Así el proyecto está en la solución y se compila siempre. La alternativa, dejarlo fuera de la solución, permite que se rompa sin aviso.
- **Playwright para .NET con xUnit 2.9**, solo Chromium. El certificado se ignora únicamente en el contexto del navegador de las pruebas.
- **Datos propios por ejecución**: correos y nombres con un sufijo único. La cuenta HR se crea invitándola y se lee el enlace con la API de Mailpit.
- **Contraseña incorrecta sobre un correo inexistente**, para no bloquear la cuenta demo al repetir la suite.
- **Desborde**: a 390 px, el ancho desplazable del documento no puede superar el ancho visible.
- **CI**: job `e2e` aparte, con contraseñas de base generadas en el momento como variables de entorno (sin archivo `.env`). Si falla, publica capturas y los registros de Compose.

## Risks / Trade-offs

- [Pruebas inestables] → esperar por elementos visibles, nunca por tiempos fijos.
- [El pipeline tarda más] → job separado; el actual no cambia.
- [La suite deja datos en la base local] → son ficticios y con sufijo; se limpian recreando el volumen.
- [Los textos dependen del idioma de la empresa demo] → localizar por atributos y rutas antes que por texto.
