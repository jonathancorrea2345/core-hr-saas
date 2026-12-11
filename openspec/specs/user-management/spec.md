# user-management Specification

## Purpose

Permite al Company Admin administrar el acceso de las cuentas de su empresa: cambiar su rol y desactivarlas de forma definitiva, sin dejar nunca a la empresa sin un Company Admin activo. Incluye las acciones de la pantalla de usuarios.

## Requirements

### Requirement: Cambiar el rol de una cuenta
La API SHALL permitir al Company Admin cambiar el rol de una cuenta de su empresa a uno de los cuatro roles de empresa. La empresa MUST salir del usuario autenticado y nunca de la petición. Si la cuenta ya tiene contraseña, sus sesiones abiertas MUST dejar de valer para que el rol nuevo rija desde el primer momento; si está pendiente, sus enlaces de invitación MUST seguir sirviendo.

#### Scenario: Cambio correcto
- **WHEN** el Company Admin cambia el rol de una cuenta activa de su empresa a Manager
- **THEN** la cuenta queda con ese rol y sus sesiones anteriores se rechazan

#### Scenario: Cuenta pendiente
- **WHEN** el Company Admin cambia el rol de una cuenta pendiente
- **THEN** la cuenta cambia de rol y el enlace de su invitación sigue sirviendo

#### Scenario: Rol no permitido
- **WHEN** la petición pide el rol Platform Admin o un rol que no existe
- **THEN** la API la rechaza y el rol no cambia

#### Scenario: Mismo rol
- **WHEN** la petición pide el rol que la cuenta ya tiene
- **THEN** la API lo acepta sin cerrar sesiones ni auditar, porque no hay nada que cambiar

#### Scenario: Cuenta desactivada
- **WHEN** se intenta cambiar el rol de una cuenta desactivada
- **THEN** la API lo rechaza como conflicto y el rol no cambia

#### Scenario: Cuenta de otra empresa
- **WHEN** el identificador pertenece a una cuenta de otra empresa o no existe
- **THEN** la API responde que no existe, sin distinguir los dos casos

#### Scenario: Otro rol o sin sesión
- **WHEN** alguien que no es Company Admin, o sin sesión, intenta cambiar un rol
- **THEN** la API lo rechaza como no autorizado o no autenticado y el rol no cambia

#### Scenario: Auditoría
- **WHEN** se cambia el rol de una cuenta
- **THEN** queda registrado quién lo hizo, cuándo, qué cuenta y el rol anterior y el nuevo

### Requirement: Desactivar una cuenta
La API SHALL permitir al Company Admin desactivar una cuenta de su empresa. La desactivación MUST ser definitiva: no hay forma de reactivar. Una cuenta desactivada MUST NOT iniciar sesión, sus sesiones abiertas MUST rechazarse y su correo MUST seguir ocupado, salvo que se anonimice al empleado de la cuenta.

#### Scenario: Desactivación correcta
- **WHEN** el Company Admin desactiva una cuenta activa de su empresa
- **THEN** la cuenta queda desactivada y sus sesiones abiertas se rechazan en la siguiente petición

#### Scenario: Cuenta pendiente
- **WHEN** el Company Admin desactiva una cuenta pendiente
- **THEN** la cuenta queda desactivada y el enlace de su invitación deja de servir

#### Scenario: Ya desactivada
- **WHEN** se intenta desactivar una cuenta que ya está desactivada
- **THEN** la API lo rechaza como conflicto y no audita nada

#### Scenario: Correo ocupado
- **WHEN** se invita el correo de una cuenta desactivada
- **THEN** la API responde el mismo conflicto que para cualquier correo con cuenta

#### Scenario: Cuenta de otra empresa
- **WHEN** el identificador pertenece a una cuenta de otra empresa o no existe
- **THEN** la API responde que no existe, sin distinguir los dos casos

#### Scenario: Otro rol o sin sesión
- **WHEN** alguien que no es Company Admin, o sin sesión, intenta desactivar una cuenta
- **THEN** la API lo rechaza como no autorizado o no autenticado y la cuenta no cambia

#### Scenario: Auditoría
- **WHEN** se desactiva una cuenta
- **THEN** queda registrado quién lo hizo, cuándo y qué cuenta

### Requirement: Siempre un Company Admin activo
Una empresa MUST conservar siempre al menos un Company Admin activo, es decir, con contraseña y no desactivado. La API MUST rechazar el cambio de rol o la desactivación que lo dejaría sin ninguno, también cuando alguien lo hace sobre su propia cuenta y cuando dos peticiones llegan a la vez.

#### Scenario: Último Company Admin
- **WHEN** el único Company Admin activo intenta cambiar su propio rol o desactivarse
- **THEN** la API lo rechaza como conflicto y la cuenta no cambia

#### Scenario: Otro Company Admin activo
- **WHEN** una empresa tiene dos Company Admin activos y uno de ellos cambia su rol o se desactiva
- **THEN** el cambio se acepta y queda el otro

#### Scenario: Company Admin pendiente
- **WHEN** el único Company Admin activo intenta salir y existe otro Company Admin que todavía no aceptó su invitación
- **THEN** la API lo rechaza, porque una cuenta pendiente no cuenta como activa

#### Scenario: Dos peticiones a la vez
- **WHEN** dos Company Admin activos se desactivan entre sí al mismo tiempo
- **THEN** solo una petición se acepta y la empresa conserva un Company Admin activo

### Requirement: Acciones en la pantalla de usuarios
La web SHALL ofrecer al Company Admin, en la pantalla de usuarios, cambiar el rol de una cuenta y desactivarla, con sus textos en español e inglés. Desactivar MUST pedir antes una confirmación que diga que no se puede deshacer.

#### Scenario: Cambiar el rol
- **WHEN** el Company Admin elige otro rol para una cuenta y lo envía
- **THEN** la web lo confirma y la lista muestra el rol nuevo

#### Scenario: Confirmar la desactivación
- **WHEN** el Company Admin pide desactivar una cuenta
- **THEN** la web muestra una confirmación con el correo de la cuenta y el aviso de que no se puede deshacer, y no desactiva nada hasta que se confirme

#### Scenario: Desactivación confirmada
- **WHEN** el Company Admin confirma la desactivación
- **THEN** la web lo informa y la lista muestra la cuenta como desactivada, sin acciones

#### Scenario: Último Company Admin
- **WHEN** la API rechaza el cambio por ser el último Company Admin activo
- **THEN** la web lo informa con ese motivo y no cambia nada

#### Scenario: Cuenta propia
- **WHEN** el Company Admin cambia su propio rol o se desactiva y la API lo acepta
- **THEN** su sesión termina y la web lo lleva a iniciar sesión

#### Scenario: Otro rol
- **WHEN** alguien que no es Company Admin intenta usar estas acciones
- **THEN** la web lo lleva a la página de no encontrado y no llama a la API
