# Aislamiento entre empresas

## Purpose

Garantiza (NFR-01) que ninguna operación lea ni modifique datos de otra empresa, con filtros de consulta de EF Core y Row-Level Security. Hoy protege `departments`, `companies` y `accounts`, todas con filtro de consulta y Row-Level Security.

## Requirements

### Requirement: Datos visibles solo para su empresa
Actuando como la empresa A, el sistema SHALL devolver únicamente los departamentos de A y MUST NOT permitir leer, modificar ni borrar los de B.

#### Scenario: Consulta
- **WHEN** la empresa A consulta departamentos
- **THEN** solo obtiene los suyos

#### Scenario: Acceso por id ajeno
- **WHEN** la empresa A lee, modifica o borra por id un departamento de B
- **THEN** no se obtiene ni se afecta ninguna fila

### Requirement: Escrituras ajenas rechazadas
El sistema MUST rechazar la inserción de filas con el `tenant_id` de otra empresa.

#### Scenario: Inserción para otra empresa
- **WHEN** la empresa A inserta un departamento con el `tenant_id` de B
- **THEN** la base de datos rechaza la operación

### Requirement: Barrera en la base de datos
El aislamiento SHALL mantenerse con los filtros de EF Core desactivados o usando SQL directo.

#### Scenario: SQL directo
- **WHEN** la empresa A consulta o modifica con SQL directo
- **THEN** solo alcanza sus propias filas

### Requirement: Sin empresa no hay datos
Sin empresa establecida, el sistema MUST NOT mostrar departamentos ni aceptar inserciones.

#### Scenario: Contexto sin empresa
- **WHEN** una operación no tiene empresa
- **THEN** no ve departamentos y sus inserciones se rechazan

### Requirement: Conexiones reutilizadas
Una conexión reutilizada del pool MUST NOT conservar la empresa anterior, y si la empresa no puede establecerse la conexión SHALL cerrarse.

#### Scenario: Reutilización
- **WHEN** una conexión usada por A la usa después una operación sin empresa
- **THEN** no ve datos de A

#### Scenario: Falla al establecer la empresa
- **WHEN** falla o se cancela el establecimiento de la empresa
- **THEN** la conexión queda cerrada

### Requirement: Rol de aplicación restringido
El rol de base de datos de la aplicación MUST NOT ser superusuario, ser dueño de las tablas ni poder saltarse Row-Level Security.

#### Scenario: Intento de cambiar el esquema
- **WHEN** el rol de la aplicación intenta crear o alterar tablas
- **THEN** la base de datos lo rechaza

### Requirement: Origen de la empresa
La empresa SHALL provenir del usuario autenticado. Ningún endpoint MUST aceptarla como parámetro de la petición.

#### Scenario: Petición autenticada
- **WHEN** una cuenta de empresa hace una petición
- **THEN** la operación actúa para la empresa de la cuenta

#### Scenario: Antes de la autenticación
- **WHEN** una petición todavía no está autenticada
- **THEN** no actúa para ninguna empresa

### Requirement: Empresas aisladas
Una empresa MUST NOT leer ni modificar los datos de otra empresa, tampoco con SQL directo.

#### Scenario: Consulta de empresas
- **WHEN** la empresa A consulta o modifica empresas
- **THEN** solo alcanza su propia empresa

### Requirement: Cuentas aisladas
Una empresa MUST NOT leer ni modificar cuentas de otra ni del Platform Admin. Antes de autenticar, la única consulta entre empresas SHALL devolver solo la empresa de un correo.

#### Scenario: Consulta de cuentas
- **WHEN** la empresa A consulta cuentas, aun con SQL directo
- **THEN** solo obtiene las suyas

### Requirement: Administración de empresas sin datos de empresa
El Platform Admin SHALL poder registrar, consultar y suspender empresas, y MUST NOT poder leer ni modificar los datos de ninguna empresa, tampoco con SQL directo. Para administrar empresas, el rol de aplicación SHALL disponer solo de operaciones acotadas, no de acceso libre a `companies`.

#### Scenario: Datos de una empresa
- **WHEN** el Platform Admin consulta cuentas o departamentos de una empresa, aun con SQL directo
- **THEN** no obtiene ninguna fila

#### Scenario: Tabla de empresas
- **WHEN** una operación sin empresa consulta `companies` directamente, aun con SQL directo
- **THEN** no obtiene ninguna fila

#### Scenario: Operaciones acotadas
- **WHEN** el Platform Admin registra, consulta o suspende empresas
- **THEN** solo alcanza los datos de empresa que esas operaciones exponen

### Requirement: Registro de empresa atómico
El registro de una empresa MUST NOT dejar una empresa sin su Company Admin ni una cuenta sin su empresa.

#### Scenario: Falla al crear la cuenta
- **WHEN** falla la creación del Company Admin inicial
- **THEN** la empresa tampoco queda creada
