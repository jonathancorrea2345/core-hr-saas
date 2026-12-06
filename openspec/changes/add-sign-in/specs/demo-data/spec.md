# Spec Delta

## Purpose

Deja el sistema listo para demostrarlo, con cuentas y empresas ficticias que permiten ver el aislamiento.

## ADDED Requirements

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

### Requirement: Contraseñas fuera del repositorio
Las contraseñas demo SHALL venir de variables de entorno.

#### Scenario: Contraseña ausente
- **WHEN** la carga está habilitada y falta una contraseña
- **THEN** la API no arranca e indica qué variable falta
