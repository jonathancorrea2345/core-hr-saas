# web-appearance Specification

## Purpose

Define cómo se presentan las pantallas de la web para que se lean y se usen con orden en un navegador real, en pantalla ancha y en pantalla estrecha, sin cambiar lo que cada pantalla hace.

## ADDED Requirements

### Requirement: Data tables keep their content inside the card

Las tablas de `/companies` y `/users` SHALL mostrar cada columna con espacio propio, alinear los encabezados con sus datos y mantener todo su contenido, incluidas las acciones de cada fila, dentro de la tarjeta que las contiene.

#### Scenario: Users table with row actions
- **WHEN** un Company Admin abre `/users` con cuentas activas y pendientes
- **THEN** cada fila muestra correo, rol y estado en columnas separadas, y el selector de rol, «Cambiar», «Reenviar» y «Desactivar» quedan agrupados dentro de la tarjeta sin salirse de ella

#### Scenario: Companies table with row actions
- **WHEN** un Platform Admin abre `/companies`
- **THEN** cada fila muestra identificador, nombre y estado en columnas separadas, y «Suspender» o «Reactivar» se distingue como una acción

### Requirement: Roles are shown with their translated name

La web SHALL mostrar el rol de una cuenta con el mismo texto traducido que ofrece el selector de rol, y SHALL NOT mostrar el nombre interno del rol.

#### Scenario: Role in the users table
- **WHEN** un Company Admin con idioma español abre `/users`
- **THEN** la columna de rol muestra «Administrador de empresa», «RR. HH.», «Jefatura» o «Empleado», y no `CompanyAdmin`, `Hr`, `Manager` ni `Employee`

#### Scenario: Role in the account page
- **WHEN** un Platform Admin abre `/account`
- **THEN** el rol se muestra con su texto traducido en el idioma de la sesión, y no como `PlatformAdmin`

### Requirement: The department tree is readable

La pantalla `/departments` SHALL presentar los departamentos como un árbol con título, sangría por nivel y, en cada fila, el campo del nombre, el selector del departamento superior y las acciones alineados y con espacio.

#### Scenario: Tree with nested departments
- **WHEN** HR abre `/departments` con un departamento que tiene subdepartamentos
- **THEN** el árbol tiene un título, cada subdepartamento aparece con más sangría que su padre y no queda pegado al formulario de creación

### Requirement: Actions that cannot be undone are visually distinct

Los botones que confirman una acción irreversible («Sí, desactivar» y «Sí, eliminar») SHALL tener un aspecto distinto del de los botones normales, de modo que se reconozcan como una acción de advertencia.

#### Scenario: Deactivation confirmation
- **WHEN** un Company Admin abre la confirmación para desactivar una cuenta
- **THEN** el botón de confirmar tiene el estilo de advertencia y el enlace «Cancelar» se distingue del texto

#### Scenario: Department deletion confirmation
- **WHEN** HR abre la confirmación para eliminar un departamento
- **THEN** el botón de confirmar tiene el estilo de advertencia

### Requirement: Form controls and links are consistent

Los selectores SHALL tener el mismo borde, relleno y separación que los campos de texto, y los enlaces dentro del contenido SHALL distinguirse del texto normal.

#### Scenario: Select next to text fields
- **WHEN** se abre `/companies/new`, `/company` o `/users`
- **THEN** los selectores se ven con el mismo borde y espacio que los campos de texto de la misma página

#### Scenario: Links inside the content
- **WHEN** se abre una pantalla con enlaces como «¿Olvidaste tu contraseña?», «Cancelar» o «Volver a iniciar sesión»
- **THEN** cada enlace se reconoce como un enlace

### Requirement: The not-found page offers a way back

La página «no encontrada» SHALL mostrarse dentro de una tarjeta como las demás pantallas y SHALL ofrecer un enlace para volver al inicio.

#### Scenario: Unknown address
- **WHEN** alguien abre una dirección que no existe
- **THEN** ve el título y el mensaje dentro de una tarjeta y un enlace «Volver al inicio» que lleva a `/`

### Requirement: Narrow screens do not overlap or widen the page

En una pantalla de 390 píxeles de ancho, el menú SHALL pasar a varias líneas sin que sus botones se superpongan, y una tabla de datos SHALL mostrarse apilada, una fila por bloque con el nombre de cada columna, sin ensanchar la página ni ocultar sus acciones.

#### Scenario: Menu on a narrow screen
- **WHEN** un Company Admin abre `/users` en una pantalla de 390 píxeles
- **THEN** todas las entradas del menú son visibles y legibles sin superponerse

#### Scenario: Table on a narrow screen
- **WHEN** un Company Admin abre `/users` en una pantalla de 390 píxeles
- **THEN** cada usuario se muestra como un bloque con sus datos etiquetados y sus acciones visibles, y la página no se desplaza horizontalmente

### Requirement: Presentation changes do not change behavior

Ordenar el aspecto SHALL NOT cambiar ninguna ruta, formulario, política de acceso, mensaje de rechazo ni llamada a la API de las pantallas existentes.

#### Scenario: Existing behavior
- **WHEN** se ejecutan las pruebas de la web existentes tras el cambio
- **THEN** todas siguen pasando sin modificar su comportamiento esperado
