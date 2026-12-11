# audit-log Specification

## Purpose

Deja constancia de quién cambió qué y cuándo en cada empresa, sin que nadie pueda alterar ese registro.

## Requirements

### Requirement: Registro de cambios de configuración
Cada cambio de la configuración de una empresa SHALL registrar la cuenta que lo hizo, el momento en UTC, el campo y su valor anterior y nuevo. Suspender o reactivar una empresa MUST registrarse del mismo modo.

#### Scenario: Edición de la configuración
- **WHEN** el Company Admin cambia el nombre de su empresa
- **THEN** queda un registro con su cuenta, el momento, el campo `name` y los valores anterior y nuevo

#### Scenario: Suspensión
- **WHEN** el Platform Admin suspende una empresa
- **THEN** queda un registro con su cuenta, el momento y el cambio de estado

#### Scenario: Sin cambios
- **WHEN** se guarda una edición con los mismos valores que ya tenía la empresa
- **THEN** no se registra nada

#### Scenario: Cambio rechazado
- **WHEN** un cambio se rechaza por datos inválidos
- **THEN** no se registra nada

### Requirement: Registro inalterable y aislado
Los registros MUST NOT poder modificarse ni borrarse, y una empresa MUST NOT poder leer los de otra.

#### Scenario: Modificar o borrar
- **WHEN** la aplicación intenta modificar o borrar un registro
- **THEN** la base de datos lo rechaza

#### Scenario: Registros de otra empresa
- **WHEN** la empresa A consulta los registros, aun con SQL directo
- **THEN** solo obtiene los suyos

### Requirement: Registro de cambios de empleados
Crear o editar un empleado SHALL registrar la cuenta, el momento, el empleado y cada campo cambiado. Para departamento, cargo, jefe y fecha de ingreso SHALL guardar los valores anterior y nuevo. Para nombre, apellido, documento, correos, teléfono y dirección MUST NOT guardar ningún valor.

#### Scenario: Cambio de teléfono
- **WHEN** HR cambia el teléfono de un empleado
- **THEN** queda un registro con el empleado y el campo, sin el teléfono anterior ni el nuevo

#### Scenario: Cambio de cargo
- **WHEN** HR cambia el cargo
- **THEN** queda un registro con el empleado y los cargos anterior y nuevo

#### Scenario: Cambio de jefe
- **WHEN** HR cambia el jefe
- **THEN** queda un registro con los identificadores del jefe anterior y del nuevo, sin sus correos ni nombres

#### Scenario: Sin cambios o rechazado
- **WHEN** se guarda sin cambios o la petición se rechaza
- **THEN** no se registra nada

### Requirement: Registro de cambios de tipos de documento
Crear, renombrar o eliminar un tipo de documento SHALL registrar la cuenta, el momento y el cambio.

#### Scenario: Renombrar un tipo
- **WHEN** el Company Admin renombra un tipo
- **THEN** queda un registro con los nombres anterior y nuevo

### Requirement: Registro de bajas y reingresos
Dar de baja, reingresar y anular una baja SHALL registrar la cuenta, el momento, el empleado, la acción y la fecha. MUST NOT guardar el motivo, porque el registro no se puede modificar y es un dato personal. Cada reporte reasignado SHALL registrarse como un cambio de jefe.

#### Scenario: Baja con reportes
- **WHEN** HR da de baja a un empleado con dos reportes
- **THEN** quedan el registro de la baja, sin el motivo, y un cambio de jefe por cada reporte

#### Scenario: Rechazada
- **WHEN** la baja o el reingreso se rechazan
- **THEN** no se registra nada

### Requirement: Registro de las ediciones de contacto del propio empleado
Cada edición de teléfono, correo personal o dirección hecha por el Employee sobre su propio perfil SHALL registrarse como la de HR: la cuenta que la hizo, el momento en UTC y cada campo cambiado, sin ningún valor. Una edición rechazada MUST NOT registrar nada.

#### Scenario: Edición correcta
- **WHEN** un Employee cambia su teléfono
- **THEN** queda un registro con su cuenta, el momento y el campo, sin el teléfono anterior ni el nuevo

#### Scenario: Edición rechazada
- **WHEN** la edición responde 409 o 400
- **THEN** no queda ningún registro

### Requirement: Registro de los cambios de foto
El sistema SHALL registrar en la auditoría cuando un empleado pone, cambia (`employee.photo_changed`) o quita (`employee.photo_removed`) su foto, con la cuenta, el empleado y el momento. La entrada MUST NOT incluir el contenido de la imagen, su nombre de archivo ni su tamaño más allá de lo necesario para el registro.

#### Scenario: Cambio de foto
- **WHEN** un Employee sube una foto
- **THEN** la auditoría guarda `employee.photo_changed` con su cuenta y su empleado, y sin el contenido

#### Scenario: Foto quitada
- **WHEN** un Employee quita su foto
- **THEN** la auditoría guarda `employee.photo_removed` con su cuenta y su empleado

### Requirement: Registro de las noticias
Crear, editar y eliminar una noticia SHALL registrarse con la cuenta que lo hizo, el momento en UTC, la acción y la noticia afectada. El registro MUST NOT guardar el título, el texto ni la imagen, y una acción rechazada MUST NOT registrar nada.

#### Scenario: Crear, editar y eliminar
- **WHEN** el Company Admin crea, edita y elimina una noticia
- **THEN** quedan tres registros con su cuenta, el momento y la noticia, sin su contenido

#### Scenario: Acción rechazada
- **WHEN** la edición responde 409 o 400, o la eliminación responde 404
- **THEN** no se registra nada
