# Proposal

## Why

Hoy solo HR entra a los empleados. Un Manager no puede consultar los datos laborales de su equipo y un Employee no puede ver su perfil ni corregir sus datos de contacto (FR-08, FR-10 y la tabla de roles), porque el sistema no sabe qué empleado es cada cuenta.

## What Changes

- Cada cuenta de empresa puede quedar vinculada a un empleado de la misma empresa, el que tiene su mismo correo laboral. El vínculo se guarda y no cambia si después se edita el correo.
- El Manager consulta, solo para lectura, los datos laborales de su equipo (sus reportes directos e indirectos activos y él mismo): nombre, correo laboral, cargo, departamento, jefe y fecha de ingreso. Nunca el documento, el teléfono, el correo personal ni la dirección.
- El Employee consulta su propio perfil completo y edita solo su teléfono, correo personal y dirección. Esos cambios se auditan.
- La web ofrece «Mi equipo» al Manager y «Mi perfil» al Employee. HR no cambia.
- Un Manager que pide un empleado fuera de su equipo recibe lo mismo que si no existiera.
- **BREAKING:** `Acceso solo para HR` deja de ser cierto: la API y la web de empleados admiten también al Manager y al Employee, con las vistas descritas.

Fuera de este cambio: privacidad (NFR-04: acceso, exportación y anonimización), organigrama (entrega 5), importación CSV (entrega 6), que el Company Admin acceda a empleados, y que el Manager o el Employee vean historiales, bajas o la lista completa de la empresa.

## Capabilities

### New Capabilities
- `employee-access`: vínculo entre cuenta y empleado, equipo del Manager y perfil del Employee.

### Modified Capabilities
- `employee-management`: el acceso a empleados deja de ser solo para HR.
- `data-model`: vínculo de la cuenta con su empleado, aislado por empresa.
- `audit-log`: ediciones de contacto hechas por el propio empleado.
- `end-to-end-tests`: recorrido del Manager y del Employee.

## Impact

Persistencia (una columna y una migración en `accounts`), autorización y consultas de empleados en la API, dos pantallas nuevas y el menú de la web, y pruebas de extremo a extremo. Toca autorización y aislamiento entre empresas, así que requiere `/security-review`. Sin dependencias nuevas.
