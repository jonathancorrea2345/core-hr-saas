# company-management Specification

## Purpose

Permite que el Platform Admin registre, consulte, suspenda y reactive empresas, y que cada Company Admin configure la suya.

## Requirements

### Requirement: Registro de empresas
El Platform Admin SHALL poder registrar una empresa con identificador, nombre, zona horaria, idioma por defecto y un Company Admin inicial con su correo y una contraseña. El registro MUST crear la empresa y su Company Admin juntos, o ninguno de los dos.

#### Scenario: Registro correcto
- **WHEN** el Platform Admin registra una empresa con datos válidos
- **THEN** la empresa queda activa y su Company Admin puede iniciar sesión con la contraseña recibida

#### Scenario: Identificador duplicado
- **WHEN** el Platform Admin registra una empresa con un identificador que ya existe
- **THEN** se rechaza y no se crea ninguna empresa ni cuenta

#### Scenario: Correo ya usado
- **WHEN** el correo del Company Admin inicial ya pertenece a otra cuenta
- **THEN** se rechaza y no se crea ninguna empresa ni cuenta

#### Scenario: Datos inválidos
- **WHEN** falta un dato, el idioma no es `es` ni `en`, la zona horaria no existe o la contraseña no cumple las reglas
- **THEN** se rechaza y no se crea ninguna empresa ni cuenta

#### Scenario: Otro rol
- **WHEN** una cuenta que no es Platform Admin intenta registrar una empresa
- **THEN** la API rechaza la petición

### Requirement: Consulta de empresas
El Platform Admin SHALL poder consultar todas las empresas con su identificador, nombre, estado y fecha de creación. Ningún dato de empleados ni de cuentas MUST formar parte de esa consulta.

#### Scenario: Listado
- **WHEN** el Platform Admin consulta las empresas
- **THEN** ve todas, activas y suspendidas, solo con esos datos

#### Scenario: Otro rol
- **WHEN** una cuenta que no es Platform Admin consulta las empresas
- **THEN** la API rechaza la petición

### Requirement: Suspensión y reactivación
El Platform Admin SHALL poder suspender y reactivar una empresa. Los datos de una empresa suspendida MUST conservarse.

#### Scenario: Suspender
- **WHEN** el Platform Admin suspende una empresa
- **THEN** sus usuarios no pueden iniciar sesión y las peticiones con una sesión ya abierta se rechazan

#### Scenario: Reactivar
- **WHEN** el Platform Admin reactiva una empresa suspendida
- **THEN** sus usuarios pueden iniciar sesión otra vez y encuentran sus datos intactos

#### Scenario: Empresa inexistente
- **WHEN** el Platform Admin suspende o reactiva una empresa que no existe
- **THEN** la API responde que no se encontró

### Requirement: Configuración de la empresa
El Company Admin SHALL poder consultar y editar el nombre, la zona horaria y el idioma por defecto de su empresa. La empresa MUST provenir de la cuenta autenticada, nunca de la petición.

#### Scenario: Edición correcta
- **WHEN** el Company Admin cambia el nombre, la zona horaria o el idioma con valores válidos
- **THEN** la empresa guarda los cambios

#### Scenario: Valores inválidos
- **WHEN** el nombre está vacío, el idioma no es `es` ni `en` o la zona horaria no existe
- **THEN** se rechaza y la empresa no cambia

#### Scenario: Identificador fijo
- **WHEN** el Company Admin intenta cambiar el identificador de su empresa
- **THEN** el identificador no cambia

#### Scenario: Otros roles
- **WHEN** una cuenta que no es Company Admin intenta editar la configuración
- **THEN** la API rechaza la petición
