# demo-data Specification

## Purpose

Deja el sistema listo para demostrarlo, con cuentas y empresas ficticias que permiten ver el aislamiento.

## Requirements

### Requirement: Carga habilitada por configuración
Cuando la configuración lo habilita, el sistema SHALL cargar un Platform Admin y dos empresas ficticias distintas, cada una con su Company Admin. Deshabilitada, MUST NOT cargar nada.

#### Scenario: Habilitada
- **WHEN** la API arranca con la carga habilitada
- **THEN** las tres cuentas pueden iniciar sesión

#### Scenario: Deshabilitada
- **WHEN** la API arranca sin habilitarla
- **THEN** no se crean empresas ni cuentas

### Requirement: Carga repetible
Repetir la carga MUST NOT duplicar datos ni cambiar las contraseñas existentes.

#### Scenario: Segundo arranque
- **WHEN** la API arranca otra vez con la carga habilitada
- **THEN** siguen existiendo las mismas empresas y cuentas

### Requirement: Contraseñas de desarrollo
En `Development`, las contraseñas demo SHALL venir de `appsettings.Development.json`: una compartida por las cuentas de las empresas y otra para el Platform Admin. Son ficticias y públicas.

#### Scenario: Desarrollo
- **WHEN** la API arranca en `Development` con la carga habilitada
- **THEN** las cuentas demo usan las contraseñas de `appsettings.Development.json`

### Requirement: Contraseñas fuera de desarrollo
Fuera de `Development`, las contraseñas demo SHALL venir de variables de entorno. La API MUST NOT arrancar si falta una o si recibe una contraseña pública de desarrollo.

#### Scenario: Contraseña ausente
- **WHEN** la carga está habilitada fuera de `Development` y falta una contraseña
- **THEN** la API no arranca e indica qué variable falta

#### Scenario: Contraseña pública
- **WHEN** la carga está habilitada fuera de `Development` con una contraseña pública de desarrollo
- **THEN** la API no arranca

### Requirement: Departamentos y cargos demo
Cuando la carga está habilitada, el sistema SHALL cargar para cada empresa ficticia una pequeña jerarquía de departamentos y un conjunto de cargos con nombres ficticios. Los departamentos SHALL cargarse solo en una empresa que no tenga ninguno. Repetir la carga MUST NOT duplicar departamentos ni cargos.

#### Scenario: Habilitada
- **WHEN** la API arranca con la carga habilitada
- **THEN** cada empresa ficticia tiene sus departamentos y sus cargos

#### Scenario: Segundo arranque
- **WHEN** la API arranca otra vez con la carga habilitada
- **THEN** no se duplican departamentos ni cargos

#### Scenario: Departamento movido o renombrado
- **WHEN** HR mueve o renombra un departamento demo y la API arranca otra vez
- **THEN** no se crea ningún departamento

### Requirement: Empleados demo
Cuando la carga está habilitada, el sistema SHALL cargar entre 15 y 25 empleados ficticios en cada empresa ficticia, repartidos en sus departamentos y cargos. Solo SHALL cargarlos en una empresa sin empleados.

#### Scenario: Primer arranque
- **WHEN** la API arranca con la carga habilitada
- **THEN** cada empresa ficticia tiene sus empleados

#### Scenario: Segundo arranque
- **WHEN** HR ha editado un empleado demo y la API arranca otra vez
- **THEN** no se crea ni se modifica ningún empleado

### Requirement: Jerarquía demo
Al cargar los empleados demo de una empresa, el sistema SHALL organizarlos en tres niveles jerárquicos, con su entrada inicial de historial.

#### Scenario: Primer arranque
- **WHEN** la API carga los empleados de una empresa ficticia sin empleados
- **THEN** hay una persona sin jefe, otras que le reportan y un tercer nivel que reporta a estas

### Requirement: Noticias demo
Cuando la carga está habilitada, el sistema SHALL cargar entre 2 y 4 noticias ficticias en cada empresa ficticia, al menos una con un enlace `https://` en el texto y al menos una con una imagen. Solo SHALL cargarlas en una empresa sin noticias, y MUST NOT crear una noticia que otra carga ya creó.

#### Scenario: Primer arranque
- **WHEN** la API arranca con la carga habilitada
- **THEN** cada empresa ficticia tiene sus noticias, una con enlace y una con imagen

#### Scenario: Segundo arranque
- **WHEN** el Company Admin ha editado o eliminado una noticia demo y la API arranca otra vez
- **THEN** no se crea ni se modifica ninguna noticia
