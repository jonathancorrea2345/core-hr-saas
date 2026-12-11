# Tasks

## 1. API de importación

- [x] 1.1 Lector de CSV (RFC 4180, BOM, saltos de línea, comillas) con límites de 1 MB y 1.000 filas, validación de encabezados y plantilla `GET /employees/import/template`; pruebas del lector y de acceso solo para HR.
- [x] 1.2 `POST /employees/import`: resolución de nombres a ids, validación por fila con las reglas del alta, unicidad dentro del archivo y contra la empresa, jefes en el mismo archivo y ciclos, todo o nada con todos los errores por fila, historial y auditoría por empleado; pruebas con PostgreSQL real, incluidos 1.000 filas, aislamiento entre empresas y altas concurrentes.

## 2. Pantalla

- [x] 2.1 Pantalla «Importar empleados» (`/employees/import`) con descarga de la plantilla, subida del archivo, resultado y tabla de errores en español e inglés, enlace en el menú de HR; revisión en Chrome con Compose a 1920 y 390 px.
  - Revisado el 2026-12-11 en `/employees/import`: formulario y tabla de errores a 1920 px; tabla de errores (sin desborde de la página) e importación correcta a 390 px; descarga de la plantilla.

## 3. Cierre

- [x] 3.1 Recorrido E2E de HR: descarga la plantilla, importa un archivo con un error y luego uno válido; dos corridas contra Compose.
- [ ] 3.2 README y `docs/design.md` (entrega 6); `npx openspec validate --all --strict`.
