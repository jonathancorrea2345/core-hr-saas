# Proposal

## Why

Los empleados todavía no tienen jefe y un cambio de cargo o departamento no deja historial con su fecha de vigencia (FR-08 y FR-13). Además, hoy dos personas que editan a la vez el mismo empleado se pisan sin aviso.

## What Changes

- HR asigna, cambia o quita el jefe directo de un empleado indicando su correo laboral. Se rechazan la autoasignación y las líneas de reporte circulares.
- Los cambios de cargo, departamento o jefe quedan en un historial con fecha de vigencia, de hoy o pasada, que HR consulta en la ficha del empleado.
- **BREAKING:** editar un empleado exige la versión que se consultó; si otra persona lo cambió, la edición se rechaza sin modificar nada.
- Los datos demo organizan a los empleados en tres niveles jerárquicos.

Fuera de este cambio: bajas y reingresos, la vista del Manager y del Employee, el organigrama y los cambios programados a futuro.

## Capabilities

### New Capabilities
- `reporting-lines`: la asignación de un jefe directo a cada empleado, sin ciclos.
- `employment-history`: el historial de cargo, departamento y jefe de cada empleado, con su fecha de vigencia.

### Modified Capabilities
- `employee-management`: se agrega el rechazo de ediciones sobre datos desactualizados.
- `audit-log`: los cambios de jefe se auditan.
- `data-model`: jefe, versión e historial con aislamiento por empresa.
- `demo-data`: jerarquía entre los empleados demo.
- `end-to-end-tests`: recorrido de jefes e historial.

## Impact

Dominio, persistencia (una tabla y dos columnas, con migración que crea el historial inicial de los empleados existentes), API de empleados, pantallas de alta y edición, datos demo y pruebas de extremo a extremo. Sin dependencias nuevas.
