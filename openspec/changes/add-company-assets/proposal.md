# Proposal

## Why

La empresa entrega a sus empleados bienes de trabajo (laptops, celulares, tarjetas de acceso, uniformes, llaves) y hoy el sistema no registra cuáles existen, quién tiene cada uno ni cuándo lo recibió o devolvió. Se pidió un módulo de activos para el MVP, con datos demo para mostrarlo.

## What Changes

- HR administra el inventario de activos de su empresa: crea, edita y retira activos. Cada activo tiene nombre, código de inventario, tipo y un estado que sale de su asignación: disponible, asignado o retirado.
- HR asigna un activo disponible a un empleado activo y registra su devolución, con fecha. Cada activo y cada empleado conservan su historial de asignaciones.
- HR ve los activos de un empleado en su ficha, incluidos los que no ha devuelto. El Employee ve solo los suyos («Mis activos») y no puede cambiarlos.
- Dar de baja a un empleado con activos sin devolver **se permite**: la ficha los sigue mostrando y HR registra la devolución cuando ocurra.
- La auditoría registra quién creó, editó, retiró, asignó o recibió la devolución de un activo y cuándo, sin guardar su contenido.
- Los datos demo de las dos empresas incluyen activos, y algunos están asignados a empleados demo.

Supuestos (a confirmar al revisar):
- Solo HR administra los activos. Company Admin, Manager y Platform Admin no tienen acceso al módulo; el Employee solo lee los suyos. Este reparto lo confirmó el usuario.
- La baja con activos sin devolver se permite (decisión del usuario), en lugar de exigir la devolución antes.
- El tipo es una lista fija: laptop, celular, tarjeta de acceso, uniforme, llave u otro.
- El código de inventario es obligatorio y único dentro de la empresa, sin distinguir mayúsculas.
- Un activo nunca se borra físicamente, para no perder su historial: se retira, y solo si no está asignado.
- Un activo tiene como máximo una asignación abierta a la vez.
- Los activos son bienes de la empresa, no datos personales: no entran en la exportación ni en la anonimización de NFR-04. El historial de asignaciones de una persona anonimizada se conserva.
- Los datos demo: entre 8 y 12 activos por empresa, la mitad o más asignados, al menos uno disponible y al menos uno con una asignación ya devuelta, y solo en una empresa sin activos.

Fuera de este cambio: valor, costo o depreciación contable, fotos o documentos del activo, reserva o solicitud de activos por el empleado, mantenimiento y garantías, importación desde CSV, avisos por correo, y que el Manager vea los activos de su equipo.

## Capabilities

### New Capabilities
- `company-assets`: inventario de activos de la empresa, administrado por HR.
- `asset-assignments`: asignación de activos a empleados, devolución, historial y consulta por HR y por el propio empleado.

### Modified Capabilities
- `employee-termination`: la baja de un empleado con activos sin devolver se permite y no los pierde.
- `audit-log`: las operaciones sobre activos se auditan.
- `demo-data`: las empresas demo incluyen activos asignados a sus empleados.
- `end-to-end-tests`: recorrido de los activos.

## Impact

Una migración con dos tablas nuevas (`assets` y `asset_assignments`), con `tenant_id`, filtro de consulta, Row-Level Security y permisos mínimos para `corehr_app`: es el punto de mayor riesgo porque toca el aislamiento entre empresas. Rutas nuevas de administración solo para HR (autorización) y una de lectura propia para el Employee. En la web, la lista y los formularios de activos para HR, los activos en la ficha del empleado, «Mis activos» en el menú del Employee y su enlace en el menú de HR. No cambia ninguna ruta ni respuesta existente; la baja solo se amplía con la lectura de los activos pendientes. Requiere `/code-review` y `/security-review` (aislamiento entre empresas, autorización y permisos de base de datos).
