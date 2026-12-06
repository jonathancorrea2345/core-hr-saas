# Entorno con contenedores

## Purpose

Permite levantar el sistema completo en una máquina limpia que solo tenga Docker.

## Requirements

### Requirement: Arranque con un solo comando
`docker compose up` SHALL iniciar `db`, `migrations`, `api`, `web` y `mail`. `api` MUST arrancar solo después de que `migrations` termine con éxito.

#### Scenario: Máquina limpia
- **WHEN** se ejecuta `docker compose up` en una máquina con Docker
- **THEN** los servicios arrancan y la bandeja de Mailpit está en `http://localhost:8025`

### Requirement: Datos persistentes
Los datos SHALL conservarse al reiniciar.

#### Scenario: Reinicio
- **WHEN** se detienen y vuelven a iniciar los contenedores
- **THEN** los datos siguen presentes

### Requirement: Configuración y HTTPS
La configuración SHALL venir de variables de entorno; `.env.example` se versiona y `.env` MUST NOT versionarse. HTTPS SHALL usar un certificado de desarrollo local.

#### Scenario: Configuración del entorno
- **WHEN** una persona copia `.env.example` a `.env` y completa los valores
- **THEN** el sistema arranca con esa configuración
