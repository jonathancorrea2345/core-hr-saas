# Spec Delta

## Purpose

Permite saber si la API y su base de datos funcionan, y verlo desde la web en español o inglés.

## ADDED Requirements

### Requirement: Estado de la API
La API SHALL exponer `GET /health`, con éxito cuando la base de datos es accesible y falla en caso contrario.

#### Scenario: Base de datos accesible
- **WHEN** se llama a `GET /health` y la base de datos responde
- **THEN** la respuesta es exitosa

#### Scenario: Base de datos inaccesible
- **WHEN** se llama a `GET /health` y la base de datos no responde
- **THEN** la respuesta indica falla

### Requirement: Página de estado
La página de inicio de la web SHALL mostrar el estado de la API en español o inglés, usando MudBlazor en lugar del Bootstrap de la plantilla, y MUST ser adaptable a escritorio, tableta y teléfono.

#### Scenario: Consulta del estado
- **WHEN** una persona abre la página de inicio
- **THEN** ve el estado de la API en el idioma elegido

### Requirement: Documentación de la API
La API SHALL ofrecer OpenAPI en desarrollo.

#### Scenario: Entorno de desarrollo
- **WHEN** la API corre en desarrollo
- **THEN** el documento OpenAPI está disponible
