# Tasks

Cada grupo es una rama, con `/code-review` y `/security-review` antes de integrarlo.

## 1. Tipos de documento

- [x] 1.1 Tabla, permisos, política y tipos de las empresas existentes y nuevas; verificar con pruebas contra PostgreSQL
- [ ] 1.2 API para listar y administrar, con auditoría (`subject_id`); verificar con pruebas de integración de rechazos, roles y aislamiento
- [ ] 1.3 Pantalla en la configuración de la empresa y documentación en `docs/design.md`; verificar con pruebas de la web y en el navegador a 1920 y 390 px

## 2. Empleados en el dominio y la API

- [ ] 2.1 Entidad y reglas del empleado; verificar con pruebas de dominio
- [ ] 2.2 Tabla `employees` con claves compuestas, índices únicos, permisos y política; verificar con pruebas contra PostgreSQL
- [ ] 2.3 Crear, consultar y editar con auditoría sin valores personales; verificar con pruebas de integración, incluidas las altas simultáneas
- [ ] 2.4 Búsqueda paginada; verificar los filtros y medir menos de 2 segundos con 5.000 empleados
- [ ] 2.5 Impedir eliminar departamentos, cargos y tipos en uso, con su mensaje en la web; verificar con pruebas de integración y de la web

## 3. Pantallas y demostración

- [ ] 3.1 Lista con filtros y páginas; verificar con pruebas de la web y en el navegador a 1920 y 390 px
- [ ] 3.2 Alta y edición conservando lo escrito ante un rechazo; verificar igual que 3.1
- [ ] 3.3 Empleados demo; verificar que repetir el arranque no los duplica
- [ ] 3.4 Recorrido de extremo a extremo y comprobación a 390 px; verificar que pasa dos veces contra Compose
- [ ] 3.5 Actualizar `README.md` y `docs/design.md`; verificar con `npx openspec validate --all`
