# Proposal

## Why

La API de 2B-1 ya permite registrar, suspender, reactivar y configurar empresas, y cambiar la contraseña inicial, pero hoy solo se puede usar llamándola a mano. Un Company Admin nuevo ni siquiera puede cambiar su contraseña desde la web, y la web lo deja usar una sesión que la API ya rechaza. Estas pantallas completan la entrega 2B-1.

## What Changes

- El Platform Admin ve en la web la lista de empresas con su estado, registra una empresa nueva con su Company Admin inicial (FR-01) y suspende o reactiva empresas (FR-02).
- El Company Admin ve y edita en la web el nombre, la zona horaria y el idioma por defecto de su empresa (FR-03); el identificador se muestra y no se edita.
- Cualquier cuenta cambia su contraseña desde la web. Una cuenta que debe cambiarla es llevada a esa pantalla desde cualquier otra.
- Cuando la API rechaza la sesión (empresa suspendida o cuenta que ya no existe), la web cierra su cookie y lleva al inicio de sesión, en lugar de seguir mostrando páginas.
- El menú muestra solo lo que corresponde al rol.
- Todos los textos existen en español y en inglés.

Son formularios renderizados en el servidor, con POST y redirección, como el inicio de sesión. La web llama a la API con el token que guarda en su cookie y no ve más datos que los que la API devuelve.

Sin cambios en la API ni en la base de datos. Quedan para 2B-2: invitar usuarios, recuperar contraseña, administrar roles y desactivar usuarios.

## Capabilities

### New Capabilities
- `company-screens`: pantallas web para administrar empresas, configurar la propia y cambiar la contraseña, con su acceso por rol y su comportamiento ante una sesión que la API rechaza.

### Modified Capabilities

Ninguna: no cambia ningún requisito existente.

## Impact

- Solo `Web`: un cliente de la API que usa el token de la sesión, páginas y endpoints de formulario, navegación y textos (`Texts.*.resx`). `Contracts` ya tiene los tipos necesarios.
- Pruebas de la web con una API simulada, como las del inicio de sesión; el recorrido contra la API real se verifica con Docker Compose.
- README y `docs/design.md`.
- Requisitos: FR-01, FR-02 y FR-03 desde la web, y parte de FR-05 (cambio de la contraseña inicial).
