# Tasks

## 1. Vínculo entre cuenta y empleado

- [ ] 1.1 Columna `accounts.employee_id`, restricciones de la base y migración; vincular al invitar y al crear un empleado, con pruebas de integración y de persistencia (aislamiento entre empresas incluido)

## 2. Manager

- [ ] 2.1 `/team` y `/team/{id}` en la API con respuestas sin datos personales y equipo por consulta recursiva; verificar con pruebas de integración (equipo, fuera del equipo, baja, 403, otra empresa, rendimiento con 5.000 empleados)
- [ ] 2.2 Pantalla «Mi equipo», menú por rol y `docs/design.md`; verificar con pruebas de la web y en el navegador a 1920 y 390 px

## 3. Employee

- [ ] 3.1 `/me` (consulta y edición de contacto) con versión y auditoría; verificar con pruebas de integración (campos ignorados, 409, baja, 403, auditoría)
- [ ] 3.2 Pantalla «Mi perfil» y `docs/design.md`; verificar con pruebas de la web y en el navegador a 1920 y 390 px

## 4. Recorrido y cierre

- [ ] 4.1 Recorrido de extremo a extremo del Manager y del Employee y comprobación a 390 px; verificar que pasa dos veces contra Compose
- [ ] 4.2 Actualizar `README.md` y `docs/design.md`; verificar con `npx openspec validate --all --strict`
