# Design

## Context

Los datos personales están en `employees` (nombre, `search_name`, documento, correo laboral y personal, teléfono, dirección), en `employee_photos` y en `accounts` (correo y nombre de usuario). El historial (`employee_assignments`) y las bajas (`employee_terminations`) apuntan al empleado por id y no repiten sus datos. La auditoría no se puede modificar y, por diseño, no guarda valores de los datos personales, solo qué campo cambió.

Los empleados no se eliminan: otras filas los referencian. `corehr_app` ya puede actualizar `employees` y `accounts` y borrar fotos.

## Goals / Non-Goals

**Goals:**
- Exportar en un solo archivo todo lo personal de un empleado.
- Anonimizar sin romper el historial, la jerarquía pasada ni la auditoría.

**Non-Goals:**
- Borrar físicamente al empleado.
- Retención automática, flujos de solicitud y copias de seguridad.

## Decisions

- **Anonimizar en el lugar, no eliminar.** Se sobrescriben los datos y la fila queda, así las claves foráneas y la historia siguen válidas. Eliminar obligaría a borrar historial y auditoría, y la auditoría es inalterable.
- **Marca `anonymized_at` en `employees`** (migración, columna opcional). Con ella la regla vive en `Domain` (`Employee.Anonymize`: exige baja, una sola vez; `Rehire` la rechaza) y la web sabe qué mostrar. Deducirlo por el texto del nombre sería frágil.
- **Valores de reemplazo.** Nombre genérico en el idioma por defecto de la empresa (como los tipos de documento iniciales). Documento `anon-{id}` y correo `anon-{id}@anonymized.invalid`: únicos, así no chocan con los índices, y con un dominio reservado que nunca recibe correo.
- **Cuentas del empleado:** las de `employee_id` igual al suyo, más las que no tienen empleado y tienen su correo laboral. Pueden ser dos. Cada una recibe `anon-{id de la cuenta}@anonymized.invalid` como correo y nombre de usuario, para no chocar con el índice único, y pierde el hash de la contraseña.
- **Todo en una transacción que bloquea la empresa.** `UserAdministration.DeactivateAsync` abre su propia transacción y rechaza una cuenta ya desactivada, así que no se llama: se usa `Account.Deactivate` solo en las que siguen activas, renovando el sello de seguridad.
- **Cuentas HR y Company Admin:** si alguna sigue sin desactivar, se rechaza todo. Así RR. HH. no gana permisos sobre cuentas y no hace falta repetir la regla del último Company Admin.
- **Carreras que el bloqueo de la empresa no cubre hoy.** La subida de foto solo toma un bloqueo consultivo por empleado: la anonimización toma ese mismo bloqueo, y la subida rechaza a un anonimizado después de obtenerlo. La invitación busca al empleado sin bloquear nada: pasará a bloquear la empresa antes de buscarlo.
- **Exportación como JSON generado al momento**, sin guardarse en el servidor. Un solo contrato para RR. HH. y para el propio empleado; la diferencia es de dónde sale el id. JSON y no CSV porque hay datos anidados (historial, bajas) y una foto.
- **La web reenvía la descarga** con el token de la sesión, como con la plantilla y las fotos, con `Cache-Control: no-store` y como adjunto.

## Risks / Trade-offs

- **Irreversible:** un error de RR. HH. no se puede deshacer. Se mitiga con la confirmación y con exigir la baja previa.
- **El motivo de la baja y las fechas se conservan:** en una empresa muy pequeña podrían permitir deducir de quién se trata. Se acepta para no perder la historia.
- **Fuera del sistema** quedan copias: archivos ya descargados, correos enviados y copias de la base.
- **El archivo exportado contiene datos sensibles:** su custodia es de quien lo descarga; queda auditado quién lo hizo.
