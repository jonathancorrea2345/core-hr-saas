# Proposal

## Why

Hoy las empresas solo existen como datos demo: nadie puede registrarlas, suspenderlas ni configurarlas, y una suspensión o una cuenta desactivada solo se nota cuando vence el token, hasta 1 hora después. Es la primera mitad de la 2B (2B-1) y deja listo el control de empresas antes de invitar usuarios (2B-2).

## What Changes

- El Platform Admin registra una empresa con su identificador único, nombre, zona horaria, idioma por defecto y un Company Admin inicial con una contraseña que él define (FR-01).
- El Platform Admin suspende y reactiva empresas; sus datos se conservan (FR-02).
- El Company Admin edita el nombre, la zona horaria y el idioma por defecto de su empresa; se rechaza una zona horaria que no exista (FR-03). Los tipos de documento de identidad esperan a la entrega de empleados.
- Una cuenta con contraseña inicial debe cambiarla antes de hacer cualquier otra cosa; hay un endpoint para cambiarla.
- La API revisa en cada petición que la cuenta esté activa y que su empresa no esté suspendida, en lugar de esperar a que venza el token.
- Los cambios de configuración de una empresa registran quién, cuándo y qué (NFR-03).

Solo la API. Las pantallas de empresas, de configuración y de cambio de contraseña van en un cambio aparte. Hasta entonces, un Company Admin nuevo cambia su contraseña llamando a la API.

Quedan para 2B-2: invitar usuarios, recuperar contraseña, administrar roles y desactivar usuarios.

## Capabilities

### New Capabilities
- `company-management`: registro, suspensión, reactivación y configuración de empresas.
- `audit-log`: registro de quién cambió qué y cuándo; en este cambio cubre la configuración de empresas.

### Modified Capabilities
- `authentication`: revalidación de la cuenta y de su empresa en cada petición, y cambio obligatorio de la contraseña inicial.
- `tenant-isolation`: el Platform Admin administra empresas sin poder leer datos de ninguna empresa.

## Impact

- Domain (suspender, reactivar y editar una empresa), Infrastructure (migraciones, acceso del Platform Admin a `companies`, auditoría), Api y Contracts.
- Migración nueva: marca de cambio obligatorio en `accounts` y tabla de auditoría con Row-Level Security.
- Requisitos: FR-01, FR-02, FR-03, parte de FR-05, NFR-01 y parte de NFR-03.
