# Proposal

## Why

Cargar una empresa con decenas o cientos de empleados uno por uno desde la pantalla de alta no es práctico. FR-15 pide que HR pueda importarlos desde un archivo CSV, con las mismas reglas que el alta individual y sin dejar datos a medias.

## What Changes

- La API recibe un archivo CSV de empleados de HR y lo importa **todo o nada**: si una sola fila falla, no se crea ningún empleado y la respuesta lista los errores por fila.
- Una plantilla descargable (`GET /employees/import/template`) define las columnas.
- Se aplican las mismas validaciones que el alta (FR-07) y las de jefes (FR-13: sin autoasignación ni ciclos), más la unicidad dentro del propio archivo.
- Los jefes se indican por correo laboral y pueden estar en el mismo archivo, en cualquier orden.
- La web ofrece a HR la pantalla «Importar empleados»: descarga de la plantilla, elección del archivo y resultado (cuántos se importaron, o la tabla de errores por fila).
- Cada empleado importado deja su entrada de auditoría y su historial inicial, igual que el alta individual.

Supuestos que se registran y se pueden cambiar:

- Departamento, cargo y tipo de documento se escriben por **nombre** y deben existir; se comparan sin distinguir mayúsculas ni tildes. Un nombre de departamento que coincide con más de uno es un error de la fila (la jerarquía permite repetir nombres en ramas distintas).
- No hay vista previa ni importación parcial: se sube, se valida y se importa en el mismo paso.
- Límite de 1.000 filas y 1 MB por archivo, para que la importación sea una sola transacción corta.
- Fuera de alcance: actualizar empleados existentes, importar fotos, importar bajas e historial anterior, y otros formatos distintos de CSV.

## Capabilities

### New Capabilities
- `employee-import`: importación de empleados desde CSV por HR, con plantilla, validación por fila y resultado todo o nada.

### Modified Capabilities

## Impact

- `CoreHr.Application`/`Infrastructure`: servicio de importación que reutiliza las reglas y la creación de empleados existentes.
- `CoreHr.Api`: dos rutas nuevas para HR; `CoreHr.Contracts`: respuestas de la importación.
- `CoreHr.Web`: pantalla nueva, enlace en el menú de HR y textos en español e inglés.
- Sin cambios de base de datos: se usan las tablas existentes.
