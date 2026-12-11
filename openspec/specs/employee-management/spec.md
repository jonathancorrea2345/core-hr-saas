# employee-management Specification

## Purpose

Permite a HR mantener el registro de las personas que trabajan en su empresa y encontrarlas.

## Requirements

### Requirement: Crear un empleado
La API SHALL permitir a HR crear un empleado con nombre, apellido, tipo y número de documento, correo laboral, fecha de ingreso, cargo y departamento, todos obligatorios, y opcionalmente teléfono, correo personal y dirección. El empleado SHALL poder existir sin cuenta de usuario.

#### Scenario: Empleado nuevo
- **WHEN** HR envía todos los datos obligatorios válidos
- **THEN** la API responde 201 y el empleado aparece en la lista

#### Scenario: Dato obligatorio ausente o inválido
- **WHEN** falta un dato obligatorio o un correo no tiene formato válido
- **THEN** la API responde 400 indicando el campo y no se crea nada

#### Scenario: Referencia ajena
- **WHEN** el cargo, departamento o tipo de documento no existe o es de otra empresa
- **THEN** la API responde 400 con el mismo mensaje en ambos casos

### Requirement: Formato de los textos
Los textos MUST guardarse sin espacios en los extremos y sin caracteres de control, con hasta 100 caracteres en nombre y apellido, 50 en el número de documento, 254 en los correos, 30 en el teléfono y 300 en la dirección. Un opcional en blanco SHALL guardarse como ausente.

#### Scenario: Texto demasiado largo
- **WHEN** HR envía un número de documento de 51 caracteres
- **THEN** la API responde 400 indicando el campo y no se guarda nada

### Requirement: Unicidad por empresa
El documento (tipo y número) y el correo laboral MUST ser únicos dentro de la empresa, sin distinguir mayúsculas ni espacios en los extremos. Otra empresa SHALL poder usar los mismos.

#### Scenario: Documento o correo repetido
- **WHEN** HR crea o edita un empleado con un documento o correo laboral de otro
- **THEN** la API responde 409 indicando cuál y no cambia nada

#### Scenario: Altas simultáneas
- **WHEN** dos peticiones crean a la vez el mismo documento
- **THEN** se crea un solo empleado y la otra responde 409

### Requirement: Consultar y editar
La API SHALL permitir a HR consultar y editar los datos de un empleado de su empresa. Un empleado de otra empresa y uno que no existe MUST dar el mismo 404.

#### Scenario: Cambio de cargo
- **WHEN** HR cambia el cargo de un empleado
- **THEN** la API responde 204 y el empleado muestra el cargo nuevo

#### Scenario: Empleado ajeno
- **WHEN** HR consulta o edita un empleado de otra empresa
- **THEN** la API responde 404

#### Scenario: Caracteres invisibles
- **WHEN** HR registra un número de documento o un correo con caracteres invisibles de formato, como los que arrastra un copiado
- **THEN** se guardan sin ellos y cuentan como el mismo valor

### Requirement: Buscar empleados
La API SHALL listar los empleados de la empresa por páginas de 20, ordenados por apellido y nombre, con filtros combinables por nombre (sin distinguir mayúsculas ni tildes), departamento, cargo y estado, e indicar el total. Sin filtro de estado SHALL listar solo los activos. MUST responder en menos de 2 segundos con 5.000 empleados.

#### Scenario: Filtros combinados
- **WHEN** HR filtra por parte del nombre y por departamento
- **THEN** solo recibe los empleados que cumplen ambos

#### Scenario: Página siguiente
- **WHEN** hay más de 20 resultados y HR pide la segunda página
- **THEN** recibe los siguientes y el mismo total

#### Scenario: Por estado
- **WHEN** HR filtra por quienes están de baja
- **THEN** solo recibe esos, sin cargo ni departamento

### Requirement: Acceso solo para HR
Solo el rol HR SHALL administrar a los empleados, en la API y en la web: crear, editar completos, dar de baja, reingresar y ver el historial. El Manager y el Employee SHALL acceder solo a las vistas de `employee-access`, y los demás roles MUST NOT acceder a los empleados.

#### Scenario: Otros roles
- **WHEN** un Platform Admin o un Company Admin pide empleados
- **THEN** recibe 403, y sin sesión 401

#### Scenario: Administración de empleados
- **WHEN** un Manager o un Employee intenta crear, editar completo, dar de baja, reingresar o ver el historial de un empleado
- **THEN** recibe 403 y no cambia nada

### Requirement: Pantallas de empleados
La web SHALL ofrecer a HR la lista con filtros y páginas, el alta y la edición, en español e inglés, cumpliendo `web-appearance` en 1920 y 390 píxeles. Un rechazo SHALL mostrarse con su motivo conservando lo escrito, sin poner datos personales en la dirección.

#### Scenario: Documento repetido en la pantalla
- **WHEN** HR guarda un documento que ya existe
- **THEN** ve el motivo y el formulario conserva lo escrito

### Requirement: Ediciones sobre datos desactualizados
Consultar un empleado SHALL entregar su versión, y editarlo MUST exigirla. Si el empleado cambió desde esa versión, la API SHALL rechazar la edición sin modificar nada.

#### Scenario: Otra persona guardó antes
- **WHEN** dos personas consultan un empleado, una guarda y después guarda la otra
- **THEN** la segunda recibe 409 y se conservan los cambios de la primera

#### Scenario: Cambia el correo del jefe
- **WHEN** cambia el correo laboral de un jefe mientras alguien edita a una persona que le reporta
- **THEN** esa edición recibe 409 y el jefe no cambia, aunque el correo anterior ya sea de otra persona

#### Scenario: Sin versión
- **WHEN** se edita sin indicar la versión
- **THEN** la API responde 400 y no cambia nada

#### Scenario: En la pantalla
- **WHEN** HR guarda un formulario desactualizado
- **THEN** ve el aviso, conserva lo escrito y puede volver a abrir el empleado para ver los datos actuales

### Requirement: Estado del empleado
Cada empleado SHALL estar activo o de baja. Quien está de baja MUST NOT poder editarse hasta reingresar, y su documento y su correo laboral SHALL seguir ocupados mientras no se anonimice.

#### Scenario: Editar a quien está de baja
- **WHEN** HR edita un empleado de baja
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Documento de quien está de baja
- **WHEN** HR crea un empleado con el documento o el correo laboral de alguien de baja que no fue anonimizado
- **THEN** la API responde 409
