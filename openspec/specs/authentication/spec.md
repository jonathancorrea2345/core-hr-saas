# authentication Specification

## Purpose

Permite que las personas con una cuenta entren al sistema y salgan de él, sin revelar qué cuentas existen.

## Requirements

### Requirement: Inicio de sesión
El sistema SHALL permitir iniciar sesión con correo y contraseña, desde la API y desde la web, en español o inglés.

#### Scenario: Credenciales correctas
- **WHEN** una persona envía su correo y contraseña correctos
- **THEN** inicia sesión

### Requirement: Rechazo sin revelar información
Un inicio de sesión rechazado MUST responder igual si la cuenta no existe, la contraseña es incorrecta, la cuenta está bloqueada o la empresa está suspendida.

#### Scenario: Cuenta inexistente o contraseña incorrecta
- **WHEN** se intenta entrar con un correo desconocido o una contraseña incorrecta
- **THEN** ambas respuestas son iguales

#### Scenario: Empresa suspendida
- **WHEN** una cuenta de una empresa suspendida envía credenciales correctas
- **THEN** no inicia sesión

### Requirement: Bloqueo temporal
Tras 5 intentos fallidos seguidos, la cuenta SHALL bloquearse durante 5 minutos.

#### Scenario: Quinto intento fallido
- **WHEN** se falla la contraseña 5 veces seguidas
- **THEN** la contraseña correcta se rechaza mientras dura el bloqueo

### Requirement: Cierre de sesión
La web SHALL permitir cerrar la sesión.

#### Scenario: Salir
- **WHEN** la persona cierra su sesión
- **THEN** las páginas protegidas piden iniciar sesión otra vez

### Requirement: Cuenta autenticada
La API SHALL informar el correo, el rol, la empresa y si debe cambiar su contraseña de la cuenta autenticada, y MUST rechazar la consulta sin autenticación.

#### Scenario: Company Admin
- **WHEN** un Company Admin consulta su cuenta
- **THEN** ve su correo, su rol y el nombre de su empresa

#### Scenario: Platform Admin
- **WHEN** el Platform Admin consulta su cuenta
- **THEN** ve su correo y su rol, sin empresa

#### Scenario: Contraseña inicial
- **WHEN** una cuenta con contraseña inicial consulta su cuenta
- **THEN** la respuesta indica que debe cambiar su contraseña

#### Scenario: Sin autenticación
- **WHEN** se consulta sin sesión
- **THEN** la API rechaza la petición

### Requirement: Revalidación en cada petición
En cada petición autenticada, la API MUST comprobar que la cuenta sigue existiendo, que su empresa no está suspendida y que el token corresponde al sello de seguridad actual de la cuenta, aunque el token siga vigente. El sello cambia cada vez que la contraseña cambia.

#### Scenario: Empresa suspendida con sesión abierta
- **WHEN** se suspende una empresa y una de sus cuentas hace una petición con un token vigente
- **THEN** la API rechaza la petición como no autenticada

#### Scenario: Cuenta inexistente
- **WHEN** una petición llega con un token vigente de una cuenta que ya no existe
- **THEN** la API rechaza la petición como no autenticada

#### Scenario: Empresa reactivada
- **WHEN** se reactiva la empresa
- **THEN** las peticiones con un token vigente vuelven a aceptarse

#### Scenario: Platform Admin
- **WHEN** el Platform Admin hace una petición
- **THEN** no depende del estado de ninguna empresa

#### Scenario: Token anterior a un cambio de contraseña
- **WHEN** la contraseña de una cuenta cambia y llega una petición con un token emitido antes del cambio
- **THEN** la API rechaza la petición como no autenticada

#### Scenario: Token sin sello
- **WHEN** llega una petición con un token vigente que no lleva el sello de seguridad
- **THEN** la API rechaza la petición como no autenticada

### Requirement: Cambio obligatorio de la contraseña inicial
Una cuenta creada con una contraseña que definió otra persona SHALL cambiarla antes de hacer cualquier otra cosa. Mientras no lo haga, la API MUST rechazar toda petición salvo consultar su cuenta y cambiar la contraseña. Al cambiar la contraseña la API MUST devolver un token nuevo, con la misma forma que el del inicio de sesión, y el token anterior deja de aceptarse.

#### Scenario: Petición antes de cambiarla
- **WHEN** una cuenta con contraseña inicial intenta otra operación
- **THEN** la API la rechaza e indica que debe cambiar su contraseña

#### Scenario: Cambio correcto
- **WHEN** la cuenta envía su contraseña actual y una nueva contraseña válida
- **THEN** la contraseña cambia, la obligación termina, la API devuelve un token nuevo con el que la cuenta puede operar con normalidad, y el token anterior deja de aceptarse

#### Scenario: Contraseña actual incorrecta
- **WHEN** la cuenta envía una contraseña actual incorrecta
- **THEN** se rechaza, la contraseña no cambia y el token actual sigue siendo válido

#### Scenario: Contraseña nueva inválida
- **WHEN** la contraseña nueva no cumple las reglas, o es igual a la actual
- **THEN** se rechaza, la obligación sigue en pie y el token actual sigue siendo válido

#### Scenario: Cambio sin obligación
- **WHEN** una cuenta que no tiene la obligación cambia su contraseña con datos correctos
- **THEN** la contraseña cambia y la API devuelve un token nuevo

#### Scenario: Sin autenticación
- **WHEN** se intenta cambiar la contraseña sin sesión
- **THEN** la API rechaza la petición

### Requirement: Intentos al cambiar la contraseña
Una contraseña actual incorrecta al cambiar la contraseña MUST contar como intento fallido del bloqueo temporal, igual que en el inicio de sesión. Mientras la cuenta esté bloqueada, la API MUST rechazar el cambio aunque la contraseña actual sea correcta.

#### Scenario: Quinto intento fallido
- **WHEN** se envía una contraseña actual incorrecta 5 veces seguidas, al cambiarla o al iniciar sesión
- **THEN** la cuenta se bloquea y se rechazan tanto el inicio de sesión como el cambio de contraseña, aunque la contraseña actual sea correcta

#### Scenario: Cambio correcto
- **WHEN** la contraseña se cambia con la contraseña actual correcta
- **THEN** los intentos fallidos acumulados se olvidan

### Requirement: Cuenta con invitación pendiente
Una cuenta que todavía no tiene contraseña porque su invitación no se aceptó MUST NOT poder iniciar sesión, y el inicio de sesión MUST responder lo mismo que para cualquier credencial no válida.

#### Scenario: Inicio de sesión de una cuenta pendiente
- **WHEN** alguien intenta iniciar sesión con el correo de una cuenta pendiente y cualquier contraseña
- **THEN** la API lo rechaza con la misma respuesta que para credenciales no válidas, sin revelar que la cuenta existe ni que está pendiente

### Requirement: Cuenta desactivada
Una cuenta desactivada MUST NOT poder iniciar sesión, y el inicio de sesión MUST responder lo mismo que para cualquier credencial no válida. En cada petición autenticada, la API MUST rechazar como no autenticada a una cuenta desactivada, aunque su token siga vigente.

#### Scenario: Inicio de sesión de una cuenta desactivada
- **WHEN** alguien intenta iniciar sesión con el correo y la contraseña correcta de una cuenta desactivada
- **THEN** la API lo rechaza con la misma respuesta que para credenciales no válidas, sin revelar que la cuenta existe ni que está desactivada

#### Scenario: Sesión abierta de una cuenta desactivada
- **WHEN** una cuenta se desactiva y hace una petición con un token vigente
- **THEN** la API rechaza la petición como no autenticada
