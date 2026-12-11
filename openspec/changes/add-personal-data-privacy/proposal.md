# Proposal

## Why

NFR-04 toma GDPR como referencia y pide acceso, exportación y anonimización de datos personales. Hoy una persona puede ver parte de sus datos en «Mi perfil», pero no puede llevárselos, y los datos de quien se fue quedan para siempre porque los empleados no se pueden eliminar.

## What Changes

- RR. HH. puede descargar en un archivo todos los datos personales de cualquier empleado de su empresa, incluida la foto.
- Cada empleado puede descargar los suyos desde «Mi perfil».
- RR. HH. puede **anonimizar a un empleado dado de baja**, con confirmación y sin vuelta atrás: se reemplazan o borran sus datos identificables, se borra su foto y su cuenta queda desactivada y sin su correo.
- Se conservan las fechas, los cargos y departamentos del historial y la baja, para que la historia de la empresa siga completa.
- Un empleado anonimizado no se puede reingresar.
- Exportar y anonimizar quedan en la auditoría.

Decisiones confirmadas por el usuario:

- Solo se anonimiza a empleados dados de baja.
- Exportan RR. HH. (cualquier empleado) y el propio empleado (sus datos).

Supuestos que se registran y se pueden cambiar:

- El archivo de exportación es JSON, con la foto incluida en base64.
- La descarga propia sigue el acceso actual de «Mi perfil» (rol Employee con registro vinculado).
- El motivo de la baja se conserva: sin nombre ni documento deja de identificar a una persona.
- Fuera de alcance: anonimización automática por plazo de retención, solicitudes del titular con flujo de aprobación, copias de seguridad, correos ya enviados y datos de cuentas sin empleado.

## Capabilities

### New Capabilities
- `personal-data-export`: descarga de los datos personales de un empleado, por RR. HH. o por el propio empleado.
- `employee-anonymization`: anonimización irreversible de un empleado dado de baja y de su cuenta.

### Modified Capabilities
- `end-to-end-tests`: se agrega el recorrido de exportación y anonimización.

## Impact

- `CoreHr.Domain`: regla de anonimización del empleado.
- `CoreHr.Infrastructure`: servicios de exportación y anonimización, y una migración que agrega la fecha de anonimización a `employees`.
- `CoreHr.Api`: rutas nuevas; `CoreHr.Contracts`: respuesta de la exportación.
- `CoreHr.Web`: enlaces de descarga, pantalla de confirmación y textos en español e inglés.
- Toca permisos y datos personales: requiere `/security-review`.
