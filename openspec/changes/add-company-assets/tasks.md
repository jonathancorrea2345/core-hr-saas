# Tasks

## 1. Datos y API

- [ ] 1.1 Tablas `assets` y `asset_assignments` con `tenant_id`, filtro de consulta, Row-Level Security, índice único parcial de una asignación abierta, código único sin distinguir mayúsculas y permisos mínimos para `corehr_app` (sin `DELETE`); dominio `Asset` (crear, editar, retirar) y las rutas del inventario solo para HR (`GET|POST /assets`, `GET|PUT /assets/{id}`, `POST /assets/{id}/retirement`) con auditoría `asset.created`, `asset.edited` y `asset.retired` sin contenido; verificar con pruebas del dominio y de integración contra PostgreSQL real (crear, límites y tipo, código repetido con otra capitalización, editar, versión vieja, retirar libre y asignado, filtros y páginas, 403 por rol, 401, 404 de otra empresa, aislamiento con `corehr_app`, auditoría sin contenido)
- [ ] 1.2 Asignar y devolver (`POST /assets/{id}/assignments` y `POST /assets/{id}/return`) con las reglas de fechas y de empleado activo, historial del activo, `GET /employees/{id}/assets` para HR y `GET /me/assets` para el Employee, auditoría `asset.assigned` y `asset.returned`, y la baja con activos sin devolver sin cambios de comportamiento; verificar con pruebas de integración (asignar, ya asignado, retirado, empleado de baja, correo desconocido, fechas no admitidas, devolver, devolver tras la baja, sin asignación abierta, historial en orden, persona anonimizada, 403 y 404 por rol y empresa, dos asignaciones simultáneas del mismo activo y una asignación simultánea con la baja)

## 2. Web

- [ ] 2.1 «Activos» en el menú de HR, lista con filtros por estado y tipo, crear y editar con rechazos explicados sin perder lo escrito, detalle con historial, y retirar con confirmación, en español e inglés; verificar con pruebas de la web (incluidas las cuentas de otros roles sin esas opciones) y en el navegador a 1920 y 390 px
- [ ] 2.2 Asignar y devolver desde el detalle del activo, sección «Activos» en la ficha del empleado para HR y «Mis activos» (`/my-assets`) para el Employee, solo lectura; verificar con pruebas de la web (incluido el Employee sin opciones de modificar y la ficha de quien ya se fue con activos sin devolver) y en el navegador a 1920 y 390 px

## 3. Recorrido y cierre

- [ ] 3.1 Activos demo: la carga de datos demo crea de 8 a 12 activos en cada empresa ficticia, la mitad o más asignados a empleados demo, uno disponible y uno con asignación devuelta, solo en una empresa sin activos, sin duplicar al repetir y sin tocar lo que HR cambió; verificar con pruebas de la carga contra PostgreSQL real (primer arranque, segundo arranque tras editar, asignar y retirar, arranques simultáneos) y viendo los activos en el navegador
- [ ] 3.2 Recorrido de extremo a extremo de crear, asignar, ver como Employee, devolver y retirar, y comprobación de las pantallas de activos a 390 px; verificar que pasa dos veces contra Compose
- [ ] 3.3 Actualizar `docs/design.md` (sección de activos y entrega 9) y `README.md` (entrega 9 y recorrido de los activos); verificar con `npx openspec validate --all --strict`
