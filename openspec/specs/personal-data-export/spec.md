# personal-data-export Specification

## Purpose

Permite obtener en un archivo todos los datos personales que el sistema guarda de un empleado, para atender su derecho de acceso y de portabilidad.

## Requirements

### Requirement: Contenido de la exportación
La exportación SHALL entregar un archivo JSON con los datos del empleado (nombre, tipo y número de documento, correos, teléfono, dirección, fecha de ingreso y de baja), su cargo, departamento y jefe actuales, su historial, sus bajas y reingresos con el motivo, y su foto en base64 con su tipo.

#### Scenario: Empleado con foto, historial y cuenta
- **WHEN** se exportan los datos de un empleado con foto, dos entradas de historial y una cuenta
- **THEN** el archivo contiene sus datos, las dos entradas, la foto y el correo y rol de la cuenta, y ningún hash de contraseña ni token

#### Scenario: Empleado sin foto ni cuenta
- **WHEN** se exportan los datos de un empleado sin foto ni cuenta
- **THEN** el archivo se entrega igual, con esos apartados vacíos

### Requirement: Cuentas en la exportación
La exportación SHALL incluir una lista con el correo, rol y estado de cada cuenta del empleado: las vinculadas a él y las que no están vinculadas a ningún empleado y tienen su correo laboral. MUST NOT incluir contraseñas ni otros secretos.

#### Scenario: Dos cuentas
- **WHEN** el empleado tiene una cuenta vinculada y otra sin vincular con su correo laboral
- **THEN** el archivo contiene las dos, sin ningún hash de contraseña ni token

### Requirement: Exportación por RR. HH.
La API SHALL permitir a HR exportar cualquier empleado de su empresa, activo o dado de baja (`GET /employees/{id}/data-export`). Otro rol MUST recibir 403, y un empleado de otra empresa MUST responder 404, igual que uno que no existe.

#### Scenario: HR exporta a quien se fue
- **WHEN** HR exporta un empleado dado de baja
- **THEN** la API responde 200 con el archivo

#### Scenario: Empleado de otra empresa
- **WHEN** HR pide la exportación de un empleado de otra empresa
- **THEN** la API responde 404

### Requirement: Exportación propia
La API SHALL permitir a cualquier cuenta de empresa con un empleado vinculado, sea cual sea su rol, exportar sus propios datos (`GET /me/data-export`). La persona MUST salir de la cuenta autenticada, nunca de un parámetro.

#### Scenario: Descargar mis datos
- **WHEN** un Employee con registro vinculado pide su exportación
- **THEN** la API responde 200 con sus datos y los de nadie más

#### Scenario: Otro rol con empleado vinculado
- **WHEN** un Manager, un HR o un Company Admin con registro vinculado pide su exportación
- **THEN** la API responde 200 con sus datos

#### Scenario: Cuenta sin empleado
- **WHEN** una cuenta de empresa sin registro vinculado pide su exportación
- **THEN** la API responde 404

### Requirement: Auditoría de la exportación
Cada exportación SHALL quedar en la auditoría con quién la hizo, cuándo y de qué empleado, sin copiar ningún dato exportado.

#### Scenario: Queda registrada
- **WHEN** HR exporta un empleado
- **THEN** hay una entrada de auditoría de exportación hecha por esa cuenta sobre ese empleado

### Requirement: Descarga en la web
La web SHALL ofrecer a HR «Descargar datos personales» en la ficha de cada empleado, y a toda cuenta de empresa «Descargar mis datos» en el menú, tenga o no un empleado vinculado, en español e inglés.

#### Scenario: Desde la ficha
- **WHEN** HR usa el enlace en la ficha de un empleado
- **THEN** el navegador descarga el archivo JSON de ese empleado

#### Scenario: Desde el menú
- **WHEN** una persona con registro vinculado, de cualquier rol, usa «Descargar mis datos»
- **THEN** el navegador descarga el archivo JSON con sus datos

#### Scenario: Cuenta sin empleado
- **WHEN** una cuenta de empresa sin registro vinculado usa «Descargar mis datos»
- **THEN** la pantalla de la cuenta explica que no tiene ficha de empleado y no hay datos que descargar

#### Scenario: Cuenta de la plataforma
- **WHEN** entra el Platform Admin
- **THEN** el menú no muestra «Descargar mis datos»
