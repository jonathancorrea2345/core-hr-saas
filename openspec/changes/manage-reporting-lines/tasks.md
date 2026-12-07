# Tasks

Cada grupo es una rama, con `/code-review` y `/security-review` antes de integrarlo.

## 1. Versión y jefes

- [x] 1.1 Rechazar ediciones desactualizadas en la base, la API y la web; verificar con pruebas de integración de dos ediciones y con pruebas de la web
- [x] 1.2 Regla de líneas de reporte en `Domain`; verificar con pruebas de dominio de autoasignación y ciclos
- [x] 1.3 Columna del jefe y asignación por la API, con auditoría; verificar con pruebas contra PostgreSQL, incluidas las asignaciones cruzadas simultáneas
- [x] 1.4 Jefe en el alta y la edición, y `docs/design.md`; verificar con pruebas de la web y en el navegador a 1920 y 390 px

## 2. Historial

- [x] 2.1 Reglas de las entradas, la fecha de vigencia y las correcciones en `Domain`; verificar con pruebas de dominio
- [x] 2.2 Tabla con permisos y política, y entradas iniciales de los empleados existentes; verificar con pruebas contra PostgreSQL
- [ ] 2.3 Registrar el historial al crear y editar, y consultarlo por la API; verificar con pruebas de integración de rechazos, roles y aislamiento
- [ ] 2.4 Fecha de vigencia e historial en las pantallas, y `docs/design.md`; verificar con pruebas de la web y en el navegador a 1920 y 390 px

## 3. Demostración y recorrido

- [ ] 3.1 Jerarquía de tres niveles en los datos demo; verificar con pruebas de integración y que repetir el arranque no cambia nada
- [ ] 3.2 Recorrido de extremo a extremo y comprobación a 390 px; verificar que pasa dos veces contra Compose
- [ ] 3.3 Actualizar `README.md` y `docs/design.md`; verificar con `npx openspec validate --all --strict`
