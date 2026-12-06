# company-screens Specification

## Purpose

Permite administrar empresas desde la web: el Platform Admin las registra, consulta, suspende y reactiva; el Company Admin configura la suya; y cualquier cuenta cambia su contraseña.

## Requirements

### Requirement: Lista y registro de empresas
La web SHALL mostrar al Platform Admin todas las empresas, activas y suspendidas, con su identificador, nombre y estado, y permitirle registrar una empresa nueva con su Company Admin inicial.

#### Scenario: Lista
- **WHEN** el Platform Admin abre la lista de empresas
- **THEN** ve cada empresa con su identificador, nombre y estado

#### Scenario: Registro correcto
- **WHEN** el Platform Admin envía el formulario de registro con datos válidos
- **THEN** la empresa aparece en la lista como activa

#### Scenario: Registro rechazado
- **WHEN** el identificador o el correo ya existen, o algún dato no es válido
- **THEN** el formulario muestra el motivo, conserva lo escrito salvo la contraseña y no crea nada

### Requirement: Suspensión y reactivación desde la web
La web SHALL permitir al Platform Admin suspender una empresa activa y reactivar una suspendida desde la lista.

#### Scenario: Suspender
- **WHEN** el Platform Admin suspende una empresa activa
- **THEN** la lista la muestra como suspendida

#### Scenario: Reactivar
- **WHEN** el Platform Admin reactiva una empresa suspendida
- **THEN** la lista la muestra como activa

### Requirement: Configuración de la empresa en la web
La web SHALL mostrar al Company Admin la configuración de su empresa y permitirle cambiar el nombre, la zona horaria y el idioma por defecto. El identificador MUST mostrarse sin poder editarse, y la zona horaria SHALL elegirse de una lista de zonas existentes.

#### Scenario: Ver la configuración
- **WHEN** el Company Admin abre la configuración
- **THEN** ve el identificador, el nombre, la zona horaria y el idioma actuales de su empresa

#### Scenario: Guardar cambios
- **WHEN** el Company Admin guarda valores válidos
- **THEN** la configuración muestra los valores nuevos

#### Scenario: Valores inválidos
- **WHEN** el Company Admin guarda un nombre vacío
- **THEN** el formulario muestra el motivo y la empresa no cambia

### Requirement: Cambio de contraseña en la web
La web SHALL permitir a cualquier cuenta autenticada cambiar su contraseña con la actual y una nueva. Una cuenta que debe cambiar su contraseña inicial MUST ser llevada a esa pantalla desde cualquier otra página protegida, y al cambiarla SHALL poder seguir usando la web sin volver a iniciar sesión.

#### Scenario: Cambio correcto
- **WHEN** la cuenta envía su contraseña actual y una nueva válida
- **THEN** la web confirma el cambio

#### Scenario: Contraseña inválida
- **WHEN** la contraseña actual es incorrecta o la nueva no cumple las reglas
- **THEN** el formulario muestra el motivo y nada cambia

#### Scenario: Contraseña inicial pendiente
- **WHEN** una cuenta que debe cambiar su contraseña abre cualquier otra página protegida
- **THEN** la web la lleva a la pantalla de cambio de contraseña

#### Scenario: Después del cambio
- **WHEN** esa cuenta cambia su contraseña
- **THEN** ya no es llevada a esa pantalla y puede abrir las demás páginas

### Requirement: Acceso por rol
Cada pantalla SHALL estar disponible solo para su rol: las empresas para el Platform Admin y la configuración para el Company Admin. El menú MUST mostrar únicamente lo que el rol puede usar.

#### Scenario: Otro rol
- **WHEN** una cuenta abre la pantalla de otro rol
- **THEN** la web la rechaza sin mostrar datos

#### Scenario: Sin sesión
- **WHEN** alguien sin sesión abre una de estas pantallas
- **THEN** la web le pide iniciar sesión

#### Scenario: Menú
- **WHEN** una cuenta inicia sesión
- **THEN** el menú ofrece las pantallas de su rol y el cambio de contraseña, y ninguna otra

### Requirement: Sesión rechazada por la API
Cuando la API rechaza la sesión, la web MUST cerrar su sesión y pedir iniciar sesión de nuevo, en lugar de seguir mostrando páginas protegidas. Cuando la API no está disponible, la web SHALL mostrar un mensaje sin cerrar la sesión.

#### Scenario: Empresa suspendida con sesión abierta
- **WHEN** la API rechaza la sesión de una cuenta cuya empresa fue suspendida
- **THEN** la web cierra su sesión y lleva al inicio de sesión

#### Scenario: API no disponible
- **WHEN** la API no responde
- **THEN** la web muestra que no está disponible y conserva la sesión

### Requirement: Textos en español e inglés
Todos los textos de estas pantallas, incluidos los mensajes de error, SHALL estar disponibles en español y en inglés según el idioma elegido.

#### Scenario: Idioma elegido
- **WHEN** la persona elige inglés
- **THEN** las pantallas y sus mensajes aparecen en inglés
