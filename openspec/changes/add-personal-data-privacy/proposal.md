# Proposal

## Why

NFR-04 toma GDPR como referencia y pide acceso, exportación y anonimización de datos personales. Hoy una persona puede ver parte de sus datos en «Mi perfil», pero no puede llevárselos, y los datos de quien se fue quedan para siempre porque los empleados no se pueden eliminar.

## What Changes

- RR. HH. puede descargar en un archivo todos los datos personales de cualquier empleado de su empresa, incluida la foto.
- Cada persona con un empleado vinculado, sea cual sea su rol, puede descargar los suyos desde el menú.
- RR. HH. puede **anonimizar a un empleado dado de baja**, con confirmación y sin vuelta atrás: se reemplazan o borran sus datos identificables, se borra su foto y su cuenta queda desactivada y sin su correo.
- Se conservan las fechas, los cargos y departamentos del historial y la baja, para que la historia de la empresa siga completa.
- Un empleado anonimizado no se puede reingresar.
- No se puede anonimizar a quien tiene una cuenta activa de HR o Company Admin: un Company Admin la desactiva o le cambia el rol antes.
- Exportar y anonimizar quedan en la auditoría.

Decisiones confirmadas por el usuario:

- Solo se anonimiza a empleados dados de baja.
- Exportan RR. HH. (cualquier empleado) y el propio empleado (sus datos).
- La descarga propia no depende del rol: basta con tener un empleado vinculado.
- Anonimizar no le da a RR. HH. el poder de desactivar cuentas de HR o Company Admin.

Supuestos que se registran y se pueden cambiar:

- El archivo de exportación es JSON, con la foto incluida en base64.
- El motivo de la baja se conserva: sin nombre ni documento deja de identificar a una persona.
- Fuera de alcance: anonimización automática por plazo de retención, solicitudes del titular con flujo de aprobación, copias de seguridad, correos ya enviados y datos de cuentas sin empleado, incluida una cuenta sin vincular que conserve un correo laboral anterior de la persona (ver `design.md`).

## Capabilities

### New Capabilities
- `personal-data-export`: descarga de los datos personales de un empleado, por RR. HH. o por el propio empleado.
- `employee-anonymization`: anonimización irreversible de un empleado dado de baja y de su cuenta.

### Modified Capabilities
- `end-to-end-tests`: se agrega el recorrido de exportación y anonimización.
- `employee-management`: el documento y el correo de un anonimizado quedan libres.
- `user-management`: el correo de una cuenta desactivada queda libre si se anonimiza a su empleado.
- `employee-termination`: un anonimizado no se puede reingresar.
- `audit-log`: se corrige que las ediciones de contacto no guardan valores, que es lo que ya hace el sistema.

## Impact

- `CoreHr.Domain`: regla de anonimización del empleado.
- `CoreHr.Infrastructure`: servicios de exportación y anonimización, y una migración que agrega la fecha de anonimización a `employees`.
- `CoreHr.Api`: rutas nuevas; `CoreHr.Contracts`: respuesta de la exportación.
- `CoreHr.Web`: enlaces de descarga, pantalla de confirmación y textos en español e inglés.
- Toca permisos y datos personales: requiere `/security-review`.
