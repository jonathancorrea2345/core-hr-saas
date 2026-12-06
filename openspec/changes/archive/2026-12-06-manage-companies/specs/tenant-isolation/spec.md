# Spec Delta

## ADDED Requirements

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
