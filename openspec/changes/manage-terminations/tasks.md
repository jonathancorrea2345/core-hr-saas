# Tasks

Cada grupo es una rama, con `/code-review` y `/security-review` antes de integrarlo.

## 1. Baja

- [x] 1.1 Reglas de la baja, su fecha y la reasignación de reportes en `Domain`; verificar con pruebas de dominio
- [x] 1.2 Columna de baja, tabla con permisos y política, y migración; verificar con pruebas contra PostgreSQL
- [x] 1.3 Dar de baja por la API, con reasignación y auditoría, y bloquear la edición y la jefatura de quien está de baja; verificar con pruebas de integración de rechazos, roles, aislamiento y simultaneidad
- [x] 1.4 Filtro por estado en la API y la web; verificar con pruebas de integración y de la web
- [x] 1.5 Pantalla de baja, historial con bajas y `docs/design.md`; verificar con pruebas de la web y en el navegador a 1920 y 390 px

## 2. Reingreso

- [x] 2.1 Reglas del reingreso, la anulación y el historial por período en `Domain`; verificar con pruebas de dominio
- [x] 2.2 Reingresar y anular por la API, con auditoría; verificar con pruebas de integración
- [ ] 2.3 Pantalla de reingreso y `docs/design.md`; verificar con pruebas de la web y en el navegador a 1920 y 390 px

## 3. Recorrido y cierre

- [ ] 3.1 Recorrido de extremo a extremo y comprobación a 390 px; verificar que pasa dos veces contra Compose
- [ ] 3.2 Actualizar `README.md` y `docs/design.md`; verificar con `npx openspec validate --all --strict`
