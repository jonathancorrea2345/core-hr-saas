# Proposal

## Why

El sistema ya tiene departamentos y cargos, pero no empleados. Es la primera parte (4A) de la entrega 4; después vienen jefes e historial (4B), bajas y recontratación (4C) y acceso de empleados y jefes (4D).

## What Changes

- Tipos de documento de identidad por empresa, con dos precargados, que administra el Company Admin (parte de FR-03).
- HR crea, edita, consulta y busca empleados, por la API y por la web (FR-07, FR-08 sin historial, FR-10 sin filtro por estado).
- No se elimina un departamento ni un cargo con empleados (FR-11, FR-12).
- Auditoría de los cambios en empleados y tipos de documento, sin valores de datos personales (NFR-03).
- Empleados ficticios en los datos demo y un recorrido nuevo en las pruebas de extremo a extremo.

Quedan fuera: jefes, historial con fecha de vigencia, bajas, acceso del empleado y del jefe, cuentas vinculadas, importación CSV y la exportación y anonimización de datos (NFR-04).

## Capabilities

### New Capabilities
- `employee-management`: registro, edición y búsqueda de empleados por HR.
- `identity-document-types`: lista de tipos de documento de cada empresa.

### Modified Capabilities
- `department-management`: no se elimina un departamento con empleados.
- `position-management`: no se elimina un cargo en uso.
- `audit-log`: cambios de empleados y tipos de documento.
- `data-model`: tablas nuevas y sujeto del registro de auditoría.
- `demo-data`: empleados ficticios.
- `end-to-end-tests`: recorrido de empleados.

## Impact

- Domain, Infrastructure (migración), Api, Contracts y Web.
- Primer dato personal de terceros en el sistema: requiere `/security-review`.
