# Design

## Context

Ver `proposal.md`. Las tablas de empresa usan `tenant_id`, filtro de EF Core y Row-Level Security. `audit_entries` registra cuenta, momento, acción, campo y valores, pero no el elemento afectado, y no admite modificaciones.

## Goals / Non-Goals

**Goals:**
- Que ningún dato personal quede en un registro que no se pueda borrar.
- Que las listas respondan en menos de 2 segundos con 5.000 empleados (NFR-07).

**Non-Goals:**
- Preparar columnas para jefes, estados o historial antes de sus entregas.

## Decisions

- **Tipos de documento en tabla propia** (`identity_document_types`), no en una lista fija: hay empresas de cualquier país. Cada empresa arranca con documento nacional de identidad y pasaporte, nombrados en su idioma por defecto. Para las empresas que ya existen, la migración los inserta.
- **Unicidad en la base**, no solo en código: índices únicos sobre `(tenant_id, document_type_id, lower(document_number))` y `(tenant_id, lower(work_email))`. El número y los correos se guardan sin espacios en los extremos.
- **Integridad entre empresas**: claves foráneas compuestas con `tenant_id` hacia departamento, cargo y tipo de documento, con `ON DELETE RESTRICT`. Así un borrado simultáneo con un alta no deja empleados sin cargo.
- **Auditoría sin valores personales**: columna nueva `subject_id` (anulable) en `audit_entries`. Para nombre, apellido, documento, correos, teléfono y dirección se guarda solo el campo; para departamento, cargo y fecha de ingreso, también los valores (identificadores). Guardar todo impediría anonimizar.
- **Fecha de ingreso** como fecha de calendario sin zona horaria (NFR-06); puede ser futura.
- **Paginación en el servidor**, 20 por página, ordenada por apellido y nombre en orden alfabético español (colación `es-x-icu`, la Ñ después de la N), igual que las listas de departamentos, cargos y tipos. El filtro de nombre busca en nombre y apellido sin distinguir mayúsculas ni tildes, contra la columna `search_name` (el nombre completo en minúsculas y sin marcas) que mantiene el dominio; se descartó la extensión `unaccent` porque el rol de las migraciones no puede crearla. El filtro de departamento toma solo ese departamento, sin sus subdepartamentos.
- **Datos personales fuera de la dirección**: los formularios envían por POST y un rechazo no devuelve lo escrito en la dirección. El filtro de nombre sí viaja en la dirección, como cualquier búsqueda.
- **Dirección** como un solo texto, porque su formato cambia según el país.

## Risks / Trade-offs

- [Cambiar de cargo o departamento antes de 4B no deja historial con vigencia] → queda en la auditoría.
- [Al rechazar un formulario hay que volver a escribirlo] → la página se vuelve a mostrar con lo escrito, sin redirigir.
- [La búsqueda por nombre con `lower(...) LIKE` recorre los empleados de la empresa] → medir con 5.000 antes de agregar un índice de texto.

- [Dos ediciones simultáneas del mismo empleado: la última reemplaza a la otra sin aviso] → aceptado en 4A; el control de versión va en 4B, antes de usar datos reales.

## Migration Plan

Una migración crea las tablas, sus políticas y permisos, agrega `subject_id` e inserta los tipos de documento de las empresas existentes. No transforma datos.

## Pantallas revisadas

- Aviso de eliminación rechazada por estar en uso, en español y con Compose, a 1920 y 390 px: `/departments`, `/positions` y `/company/document-types`.
- Orden alfabético de `/departments`, con un nombre acentuado, a 1920 y 390 px.
- Lista `/employees` en español, con filtros, dos páginas y un nombre y un correo largos, a 1920 y 390 px.
- Alta `/employees/new` (vacía y con un rechazo real por correo repetido) y edición `/employees/{id}/edit`, en español, a 1920 y 390 px, con las confirmaciones en la lista.
- Tras permitir que los formularios se encojan: alta de empleado a 390 px, lista a 1920 px e inicio de sesión a 1920 y 390 px.
- Todos los formularios tras los ajustes de la revisión, en español, a 1920 y 390 px: ingreso, recuperación y restablecimiento de contraseña, aceptación de invitación, cambio de contraseña, empresa, tipos de documento, usuarios, registro de empresa, departamentos, cargos, y lista, alta y edición de empleados.
