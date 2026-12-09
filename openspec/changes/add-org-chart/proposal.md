# Proposal

## Why

La empresa todavía no puede ver cómo se organiza su gente: las líneas de reporte existen (FR-13) pero solo se ven de una en una, en la ficha de cada empleado. El organigrama (FR-14) es el modo de ver toda la estructura, y la tabla de roles dice que lo ve cualquier cuenta de la empresa, incluido el Employee.

## What Changes

- La API entrega el organigrama de la empresa: todos los empleados activos con su jefe directo, nombre y cargo, y nada más. Lo puede pedir cualquier cuenta de la empresa (Company Admin, HR, Manager y Employee), tenga o no un empleado vinculado.
- La web ofrece «Organigrama» en el menú de esos cuatro roles: un árbol con nodos que se expanden y se contraen, y una búsqueda por nombre que abre el camino hasta cada coincidencia.
- Quien se fue de la empresa no aparece. Quien queda sin jefe activo aparece como raíz.
- No cambia ninguna ruta ni respuesta existente.

Fuera de este cambio: un dibujo de cajas y líneas, exportar o imprimir, fotos, ver a quienes se fueron, vistas por departamento, y que el Platform Admin lo vea (no tiene acceso a datos de empleados). Privacidad (NFR-04) e importación CSV siguen siendo entregas aparte.

## Capabilities

### New Capabilities
- `org-chart`: organigrama de la empresa, por la API y por la web.

### Modified Capabilities
- `end-to-end-tests`: recorrido del organigrama.

## Impact

Una ruta nueva de solo lectura en la API, una pantalla y una entrada de menú en la web, y pruebas. Sin migración ni dependencias nuevas. Expone nombre y cargo de todos los empleados activos a cualquier cuenta de la empresa, que es lo que pide FR-14; no expone correo, documento ni datos de contacto. Como toca autorización y aislamiento entre empresas, requiere `/security-review`.
