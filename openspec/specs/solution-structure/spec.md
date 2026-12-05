# Estructura de la solución

## Purpose

Define la organización de los proyectos y las dependencias permitidas entre capas, para que Clean Architecture se verifique de forma automática.

## Requirements

### Requirement: Plataforma y calidad comunes
Todos los proyectos SHALL apuntar a .NET 10, con el SDK fijado en `global.json`, tipos de referencia anulables y advertencias tratadas como errores.

#### Scenario: Compilación limpia
- **WHEN** se ejecuta `dotnet build`
- **THEN** la compilación termina sin advertencias ni errores

### Requirement: Dependencias entre capas
Las dependencias SHALL apuntar hacia adentro: `Domain` no depende de nada, `Application` de `Domain`, `Infrastructure` de `Application`, y `Web` solo de `Contracts`. `Domain`, `Application` y `Contracts` MUST NOT tener referencias a paquetes.

#### Scenario: Referencia prohibida
- **WHEN** un proyecto agrega una referencia no permitida
- **THEN** la prueba de dependencias falla
