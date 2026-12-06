# Proposal

## Why

Hoy nadie puede entrar al sistema y la tabla `companies` no tiene Row-Level Security. Es la primera mitad de la entrega 2 (2A): permitir iniciar sesión y comprobar que cada empresa queda aislada.

## What Changes

- Row-Level Security en `companies` y en las tablas de cuentas.
- Inicio y cierre de sesión en la API y en la web, en español e inglés.
- Roles fijos, con un rol por cuenta.
- Carga repetible de datos demo, habilitada por configuración: un Platform Admin y dos empresas con su Company Admin.

Quedan para 2B: registrar, suspender y configurar empresas, invitar usuarios, recuperar contraseña, administrar roles y desactivar usuarios, auditoría y validación de la zona horaria.

## Capabilities

### New Capabilities
- `authentication`: inicio y cierre de sesión, y datos de la cuenta autenticada.
- `demo-data`: carga de las cuentas y empresas de demostración.

### Modified Capabilities
- `tenant-isolation`: la empresa proviene de la cuenta autenticada, y el aislamiento cubre `companies` y las cuentas.

## Impact

- Infrastructure (ASP.NET Core Identity, migración), Api, Contracts y Web.
- `compose.yaml`, `.env.example` y volúmenes para las claves de DataProtection.
- Requisitos: parte de FR-05, el rechazo de empresas suspendidas de FR-02, NFR-01, NFR-02 y NFR-05.
