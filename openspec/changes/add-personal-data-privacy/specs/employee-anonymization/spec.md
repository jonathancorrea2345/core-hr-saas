# Spec Delta

## Purpose

Permite a RR. HH. quitar de forma irreversible los datos que identifican a una persona que ya se fue, conservando la historia de la empresa.

## ADDED Requirements

### Requirement: Solo empleados dados de baja
La API SHALL permitir a HR anonimizar un empleado de su empresa que está dado de baja (`POST /employees/{id}/anonymization`, con la versión consultada). Un empleado activo, uno ya anonimizado o una versión desactualizada MUST responder 409 sin cambiar nada. Otro rol MUST recibir 403, y un empleado de otra empresa, 404.

#### Scenario: Anonimizar a quien se fue
- **WHEN** HR anonimiza un empleado dado de baja con su versión actual
- **THEN** la API responde 204 y sus datos quedan anonimizados

#### Scenario: Empleado activo
- **WHEN** HR intenta anonimizar un empleado activo
- **THEN** la API responde 409 y sus datos no cambian

#### Scenario: Repetir
- **WHEN** HR anonimiza otra vez al mismo empleado
- **THEN** la API responde 409

### Requirement: Datos que se quitan
La anonimización SHALL reemplazar el nombre por un texto genérico en el idioma de la empresa, y el documento y el correo laboral por valores únicos que no identifican a nadie. SHALL borrar el teléfono, el correo personal, la dirección y la foto. Ningún dato anterior MUST poder consultarse después.

#### Scenario: Después de anonimizar
- **WHEN** HR consulta, busca o exporta al empleado anonimizado
- **THEN** no aparecen su nombre, documento, correos, teléfono, dirección ni foto anteriores

#### Scenario: Los datos quedan libres
- **WHEN** HR registra a otra persona con el documento o el correo laboral que tenía el anonimizado
- **THEN** el alta se acepta

### Requirement: Cuenta del anonimizado
Si el empleado tiene una cuenta, vinculada o con su correo laboral, la anonimización SHALL desactivarla, cerrar sus sesiones y reemplazar su correo. MUST rechazarse con 409 si es el último Company Admin activo de la empresa.

#### Scenario: La cuenta deja de entrar
- **WHEN** se anonimiza un empleado con cuenta
- **THEN** esa cuenta no puede iniciar sesión ni recuperar la contraseña, y su correo anterior se puede invitar de nuevo

#### Scenario: Último Company Admin
- **WHEN** la cuenta del empleado es el último Company Admin activo
- **THEN** la API responde 409 y no cambia nada

### Requirement: Historia que se conserva
La anonimización SHALL conservar las fechas de ingreso y baja, el motivo de la baja y el historial de cargos y departamentos. La anonimización MUST ser atómica y quedar en la auditoría con quién y cuándo, sin ningún dato anterior.

#### Scenario: El historial sigue
- **WHEN** HR consulta el historial del empleado anonimizado
- **THEN** ve las mismas entradas y fechas que antes

#### Scenario: Reportes pasados
- **WHEN** el historial de otro empleado nombra al anonimizado como jefe
- **THEN** muestra el nombre genérico

### Requirement: El anonimizado no vuelve
Un empleado anonimizado MUST NOT poder reingresarse ni editarse.

#### Scenario: Intento de reingreso
- **WHEN** HR intenta reingresar un empleado anonimizado
- **THEN** la API responde 409

### Requirement: Pantalla de anonimización
La web SHALL ofrecer a HR «Anonimizar» solo en la ficha de un empleado dado de baja, con una confirmación que explique que no se puede deshacer. La ficha de un anonimizado SHALL decirlo y MUST NOT ofrecer reingreso ni anonimización. Las pantallas SHALL estar en español e inglés y usarse a 390 px sin desbordar.

#### Scenario: Confirmar
- **WHEN** HR confirma la anonimización
- **THEN** la ficha dice que el empleado fue anonimizado y ya no ofrece reingresarlo

#### Scenario: Empleado activo
- **WHEN** HR abre la ficha de un empleado activo
- **THEN** no aparece «Anonimizar»
