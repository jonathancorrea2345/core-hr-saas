# employee-access Specification

## Purpose

Permite al Manager consultar los datos laborales de su equipo y al Employee consultar su perfil y editar sus datos de contacto, sin ver más de lo que su rol permite.

## Requirements

### Requirement: Vínculo entre cuenta y empleado
Una cuenta de empresa SHALL poder estar vinculada a un único empleado de su misma empresa, el que tiene su correo como correo laboral, y un empleado MUST tener como máximo una cuenta vinculada. El vínculo se hace al invitar si el empleado ya existe, o al crear el empleado si la cuenta ya existe, y no cambia aunque después se edite el correo laboral. Una cuenta sin vínculo no ve ningún empleado.

#### Scenario: Invitar a quien ya es empleado
- **WHEN** el Company Admin invita a un correo que es el correo laboral de un empleado de su empresa
- **THEN** la cuenta nueva queda vinculada a ese empleado

#### Scenario: Crear al empleado de una cuenta
- **WHEN** HR crea un empleado con el correo laboral de una cuenta de su empresa sin vínculo
- **THEN** esa cuenta queda vinculada al empleado nuevo

#### Scenario: El correo cambia después
- **WHEN** HR edita el correo laboral de un empleado con cuenta vinculada
- **THEN** la cuenta sigue vinculada a ese empleado

#### Scenario: Cuenta sin empleado
- **WHEN** un Manager o un Employee sin vínculo pide empleados
- **THEN** no recibe ninguno

### Requirement: Equipo del Manager
La API SHALL permitir al Manager listar y consultar a su equipo: él mismo y los empleados activos que le reportan directa o indirectamente. Solo SHALL entregar nombre, correo laboral, cargo, departamento, jefe y fecha de ingreso, nunca documento, teléfono, correo personal ni dirección, y no SHALL permitirle modificar nada. Pedir un empleado fuera de su equipo MUST responder igual que uno inexistente.

#### Scenario: Lista del equipo
- **WHEN** un Manager con dos reportes directos y uno indirecto lista empleados
- **THEN** recibe a esas tres personas y a él mismo, con sus datos laborales

#### Scenario: Datos personales ocultos
- **WHEN** un Manager consulta a alguien de su equipo
- **THEN** la respuesta no incluye documento, teléfono, correo personal ni dirección

#### Scenario: Fuera del equipo
- **WHEN** un Manager consulta a un empleado que no está en su equipo, de su empresa o de otra
- **THEN** recibe 404, igual que con un identificador inexistente

#### Scenario: Quien dejó el equipo
- **WHEN** alguien del equipo de un Manager es dado de baja
- **THEN** deja de aparecer en su lista

#### Scenario: Sin escritura
- **WHEN** un Manager intenta crear, editar, dar de baja o reingresar a un empleado
- **THEN** la API responde 403 y no cambia nada

### Requirement: Perfil del Employee
La API SHALL permitir al Employee consultar su propio perfil, con todos sus datos y sin acceso a ningún otro empleado, y editar solo su teléfono, correo personal y dirección, con la versión del empleado como exige la edición de HR. Un cambio simultáneo SHALL responder 409 sin guardar nada, y quien dejó la empresa MUST NOT poder editar.

#### Scenario: Ver el perfil
- **WHEN** un Employee consulta su perfil
- **THEN** recibe sus datos personales y laborales y su versión

#### Scenario: Editar el contacto
- **WHEN** un Employee guarda otro teléfono, correo personal y dirección
- **THEN** el empleado queda con esos datos y su versión aumenta

#### Scenario: Otros campos
- **WHEN** la petición del Employee incluye nombre, documento, cargo, departamento, jefe o correo laboral
- **THEN** la API los ignora y no los cambia

#### Scenario: Versión desactualizada
- **WHEN** HR cambió al empleado después de que su Employee abrió el formulario
- **THEN** la API responde 409 sin guardar nada

#### Scenario: Otro empleado
- **WHEN** un Employee pide los empleados de la lista o el perfil de otra persona
- **THEN** la API responde 403

### Requirement: Pantallas del Manager y del Employee
La web SHALL ofrecer al Manager «Mi equipo» y al Employee «Mi perfil», en español e inglés, cumpliendo `web-appearance` en 1920 y 390 píxeles, y SHALL mantener las pantallas de empleados de HR sin cambios. Un rechazo SHALL mostrarse con su motivo conservando lo escrito.

#### Scenario: Menú por rol
- **WHEN** un Manager o un Employee inicia sesión
- **THEN** ve en el menú solo su pantalla y no las de HR ni las de administración

#### Scenario: Perfil rechazado
- **WHEN** el Employee guarda un correo personal mal formado
- **THEN** ve el motivo y el formulario conserva lo escrito
