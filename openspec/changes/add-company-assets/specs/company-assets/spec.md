# Spec Delta

## Purpose

Permite a HR llevar el inventario de los activos de su empresa (laptops, celulares, tarjetas de acceso, uniformes, llaves), con el mismo aislamiento entre empresas que el resto de los datos.

## ADDED Requirements

### Requirement: Administrar el inventario
La API SHALL permitir a HR crear un activo con nombre (hasta 100 caracteres), código de inventario (hasta 50), tipo (laptop, celular, tarjeta de acceso, uniforme, llave u otro) y editarlo indicando la versión consultada. El código MUST ser único dentro de la empresa sin distinguir mayúsculas. La empresa MUST salir de la cuenta autenticada, nunca de la petición.

#### Scenario: Crear
- **WHEN** HR crea un activo con nombre, código y tipo válidos
- **THEN** la API responde 201 con el activo, su versión y el estado «disponible»

#### Scenario: Datos inválidos
- **WHEN** el nombre o el código están vacíos o pasan el límite, o el tipo no es uno de la lista
- **THEN** la API responde 400 indicando el campo y no guarda nada

#### Scenario: Código repetido
- **WHEN** HR usa un código que ya tiene otro activo de la empresa, aunque difiera en mayúsculas
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Editar con la versión vieja
- **WHEN** HR edita con una versión que ya cambió
- **THEN** la API responde 409 y no cambia nada

### Requirement: Retirar un activo
La API SHALL permitir a HR retirar un activo que no esté asignado, y MUST NOT permitir retirarlo asignado. Un activo MUST NOT borrarse nunca: retirado conserva su historial, no se puede asignar y se distingue en la lista.

#### Scenario: Retirar
- **WHEN** HR retira un activo disponible
- **THEN** la API responde 204 y el activo queda «retirado», con su historial intacto

#### Scenario: Retirar uno asignado
- **WHEN** HR intenta retirar un activo que un empleado tiene asignado
- **THEN** la API responde 409 y no cambia nada

### Requirement: Consultar el inventario
La API SHALL entregar a HR los activos de su empresa en páginas de 20, con su estado (disponible, asignado o retirado) y, si está asignado, a quién, y cada activo por separado con su historial. El estado MUST salir de las asignaciones y no de un dato que se edite aparte.

#### Scenario: Lista
- **WHEN** HR pide los activos
- **THEN** recibe los de su empresa con nombre, código, tipo, estado y, si está asignado, el empleado

#### Scenario: Filtrar
- **WHEN** HR filtra por estado o por tipo
- **THEN** recibe solo los activos que cumplen el filtro

#### Scenario: Otra empresa
- **WHEN** HR pide un activo de otra empresa
- **THEN** recibe 404, igual que si no existiera

### Requirement: Quién administra los activos
Solo HR SHALL poder crear, editar, retirar y consultar el inventario. Company Admin, Manager, Employee y Platform Admin MUST NOT poder hacerlo, y quien no inició sesión tampoco.

#### Scenario: Otros roles
- **WHEN** Company Admin, Manager, Employee, Platform Admin o alguien sin sesión intentan crear, editar, retirar o consultar el inventario
- **THEN** reciben 403, 403, 403, 403 y 401, respectivamente, y no cambia nada

### Requirement: Almacenamiento aislado
Los activos SHALL guardarse con la empresa a la que pertenecen, con filtro de consulta y política de Row-Level Security como el resto de los datos de empresa, y `corehr_app` MUST tener solo los permisos de datos que necesita sobre ellos.

#### Scenario: Aislamiento
- **WHEN** una cuenta de una empresa consulta activos con la base de datos como `corehr_app`
- **THEN** la base de datos solo le entrega los de su empresa, aunque la consulta no filtre

### Requirement: Pantallas del inventario
La web SHALL ofrecer a HR «Activos» en el menú, con la lista y sus filtros y los formularios para crear, editar y retirar, en español e inglés. MUST explicar cada rechazo de la API sin perder lo escrito, y funcionar en pantalla estrecha. Ninguna otra cuenta MUST ver esas pantallas ni su enlace.

#### Scenario: Crear
- **WHEN** HR completa el formulario y lo guarda
- **THEN** el activo aparece en la lista como disponible

#### Scenario: Código repetido
- **WHEN** HR guarda un activo con un código ya usado
- **THEN** la pantalla explica el rechazo y conserva lo escrito
