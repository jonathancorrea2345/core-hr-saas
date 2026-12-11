# Spec Delta

## Purpose

Permite a HR asignar activos a empleados y registrar su devolución, conserva el historial de cada activo y de cada empleado, y deja que cada empleado vea los activos que tiene.

## ADDED Requirements

### Requirement: Asignar un activo
La API SHALL permitir a HR asignar un activo disponible a un empleado activo indicando la fecha de entrega y la versión consultada del activo. Un activo MUST tener como máximo una asignación abierta. La fecha MUST NOT ser futura, anterior a la fecha de ingreso del empleado ni anterior a la devolución anterior de ese activo.

#### Scenario: Asignar
- **WHEN** HR asigna un activo disponible a un empleado activo con la fecha de hoy
- **THEN** la API responde 201 con la asignación y el activo pasa a «asignado»

#### Scenario: Ya asignado o retirado
- **WHEN** HR asigna un activo que ya está asignado, o retirado
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Empleado de baja
- **WHEN** HR asigna un activo a un empleado que ya dejó la empresa
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Fecha no admitida
- **WHEN** la fecha es futura, anterior al ingreso del empleado o anterior a la devolución anterior del activo
- **THEN** la API responde 400 indicando el campo y no cambia nada

### Requirement: Devolver un activo
La API SHALL permitir a HR registrar la devolución de un activo asignado con su fecha, incluso cuando el empleado ya dejó la empresa. La fecha MUST NOT ser futura ni anterior a la de entrega. Tras la devolución el activo MUST quedar disponible.

#### Scenario: Devolver
- **WHEN** HR registra la devolución de un activo asignado con la fecha de hoy
- **THEN** la API responde 204, la asignación queda cerrada y el activo vuelve a «disponible»

#### Scenario: Devolver tras la baja
- **WHEN** HR registra la devolución de un activo que tiene un empleado que ya dejó la empresa
- **THEN** la API responde 204 y el activo vuelve a «disponible»

#### Scenario: Sin asignación abierta
- **WHEN** HR registra la devolución de un activo que no está asignado
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Fecha no admitida
- **WHEN** la fecha de devolución es futura o anterior a la de entrega
- **THEN** la API responde 400 indicando el campo y no cambia nada

### Requirement: Historial de asignaciones
La API SHALL conservar cada asignación con su fecha de entrega y de devolución, y entregar a HR el historial de un activo y el de un empleado, la más reciente primero. Las asignaciones MUST NOT borrarse, tampoco cuando el empleado se anonimiza.

#### Scenario: Historial del activo
- **WHEN** HR consulta un activo que tuvo dos empleados
- **THEN** ve las dos asignaciones, con quién y las fechas, la más reciente primero

#### Scenario: Persona anonimizada
- **WHEN** se anonimiza a un empleado que tuvo activos
- **THEN** las asignaciones siguen en el historial del activo, con el nombre ya anonimizado

### Requirement: Activos de un empleado
La API SHALL entregar a HR los activos de cualquier empleado de su empresa, con los asignados sin devolver aparte de los devueltos, y a cada Employee con un empleado vinculado solo los suyos, sin poder modificarlos. La persona MUST salir de la cuenta autenticada, nunca de la petición. Manager, Company Admin y Platform Admin MUST NOT recibirlos.

#### Scenario: HR en la ficha
- **WHEN** HR consulta los activos de un empleado
- **THEN** recibe los que tiene asignados y los que ya devolvió

#### Scenario: El propio Employee
- **WHEN** un Employee pide sus activos
- **THEN** recibe solo los suyos, sin los de otras personas

#### Scenario: Sin ficha
- **WHEN** una cuenta de Employee sin empleado vinculado pide sus activos
- **THEN** recibe 404

#### Scenario: Otros roles
- **WHEN** Manager, Company Admin o Platform Admin piden los activos de un empleado
- **THEN** reciben 403 y no ven nada

### Requirement: Asignaciones aisladas
Las asignaciones SHALL guardarse con la empresa, con filtro de consulta y política de Row-Level Security, y `corehr_app` MUST tener solo los permisos de datos que necesita sobre ellas.

#### Scenario: Aislamiento
- **WHEN** una cuenta de una empresa consulta asignaciones con la base de datos como `corehr_app`
- **THEN** la base de datos solo le entrega las de su empresa, aunque la consulta no filtre

### Requirement: Pantallas de asignación
La web SHALL ofrecer a HR asignar y devolver un activo desde el inventario y ver los activos de un empleado en su ficha, y al Employee «Mis activos» en el menú, en español e inglés. MUST explicar cada rechazo sin perder lo escrito y funcionar en pantalla estrecha. El Employee MUST NOT ver opciones de modificar.

#### Scenario: Asignar y devolver
- **WHEN** HR asigna un activo a un empleado y luego registra su devolución
- **THEN** la ficha del empleado muestra el activo asignado y después como devuelto

#### Scenario: Mis activos
- **WHEN** un Employee abre «Mis activos»
- **THEN** ve los activos que tiene asignados y ninguna opción de asignar, devolver ni editar
