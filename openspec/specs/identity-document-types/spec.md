# identity-document-types Specification

## Purpose

Permite que cada empresa defina los tipos de documento de identidad con los que registra a sus empleados.

## Requirements

### Requirement: Tipos iniciales
Toda empresa SHALL tener al registrarse dos tipos de documento, documento nacional de identidad y pasaporte, nombrados en su idioma por defecto. Las empresas anteriores a este cambio SHALL recibirlos también.

#### Scenario: Empresa nueva
- **WHEN** el Platform Admin registra una empresa en inglés
- **THEN** la empresa tiene los tipos «National ID» y «Passport»

#### Scenario: Empresa existente
- **WHEN** se actualiza un sistema que ya tenía empresas
- **THEN** cada una tiene los dos tipos en su idioma

### Requirement: Administrar tipos de documento
El Company Admin SHALL poder crear, renombrar y eliminar tipos de su empresa, y HR SHALL poder listarlos. El nombre MUST ser obligatorio, único en la empresa sin distinguir mayúsculas, de hasta 100 caracteres y sin caracteres de control. Un tipo en uso MUST NOT poder eliminarse.

#### Scenario: Nombre repetido
- **WHEN** el Company Admin crea un tipo con un nombre que ya existe
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Tipo en uso
- **WHEN** el Company Admin elimina un tipo que usa algún empleado
- **THEN** la API responde 409 y el tipo se conserva

#### Scenario: Tipo de otra empresa
- **WHEN** se renombra o elimina un tipo de otra empresa o uno que no existe
- **THEN** la API responde 404 en ambos casos

### Requirement: Pantalla de tipos de documento
La web SHALL permitir al Company Admin administrar los tipos desde la configuración de la empresa, con confirmación antes de eliminar, en español e inglés, cumpliendo `web-appearance`.

#### Scenario: Eliminar con confirmación
- **WHEN** el Company Admin pide eliminar un tipo
- **THEN** solo se elimina al confirmar
