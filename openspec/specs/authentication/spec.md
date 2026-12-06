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
La API SHALL informar el correo, el rol y la empresa de la cuenta autenticada, y MUST rechazar la consulta sin autenticación.

#### Scenario: Company Admin
- **WHEN** un Company Admin consulta su cuenta
- **THEN** ve su correo, su rol y el nombre de su empresa

#### Scenario: Platform Admin
- **WHEN** el Platform Admin consulta su cuenta
- **THEN** ve su correo y su rol, sin empresa

#### Scenario: Sin autenticación
- **WHEN** se consulta sin sesión
- **THEN** la API rechaza la petición
