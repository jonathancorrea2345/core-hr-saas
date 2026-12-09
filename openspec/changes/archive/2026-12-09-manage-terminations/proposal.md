# Proposal

## Why

HR no puede registrar que una persona dejó la empresa ni que volvió (FR-09): hoy todos los empleados figuran como activos y la única forma de reflejar una salida sería no hacer nada.

## What Changes

- HR da de baja a un empleado con fecha, de hoy o pasada, y un motivo de una lista fija. El registro no se borra.
- Si tiene reportes directos, en la misma baja indica el jefe al que pasan todos.
- HR reingresa a la misma persona con su cargo, departamento y jefe. Con la misma fecha de la baja, el reingreso la anula.
- Quien está de baja no puede ser jefe ni editarse, y no impide eliminar un departamento ni un cargo.
- El historial muestra las bajas y los reingresos.
- **BREAKING:** la lista de empleados muestra por defecto solo los activos y permite filtrar por estado.

Fuera de este cambio: bajas programadas a futuro, la cuenta de usuario del empleado (4D), la vista del Manager y del Employee, y la anonimización.

## Capabilities

### New Capabilities
- `employee-termination`: dar de baja a un empleado, anular una baja y reingresarlo.

### Modified Capabilities
- `employee-management`: filtro por estado en la búsqueda y bloqueo de la edición de quien está de baja.
- `employment-history`: bajas y reingresos en el historial.
- `reporting-lines`: solo un empleado activo puede ser jefe.
- `department-management`: solo los empleados activos impiden eliminar un departamento.
- `position-management`: solo los empleados activos mantienen un cargo en uso.
- `audit-log`: las bajas y los reingresos se auditan.
- `data-model`: bajas aisladas por empresa.
- `end-to-end-tests`: recorrido de baja y reingreso.

## Impact

Dominio, persistencia (una tabla nueva, una columna y columnas que pasan a admitir vacío), API y pantallas de empleados, y pruebas de extremo a extremo. Sin dependencias nuevas.
