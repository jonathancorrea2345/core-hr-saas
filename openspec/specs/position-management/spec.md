# position-management Specification

## Purpose

Permite a HR mantener el catálogo de cargos de su empresa: crearlos, listarlos, renombrarlos y eliminarlos, sin nombres repetidos. Incluye la pantalla de cargos.

## Requirements

### Requirement: Crear y listar cargos
La API SHALL permitir a HR crear un cargo de su empresa con un nombre y listar los cargos de su empresa. La empresa MUST salir del usuario autenticado y nunca de la petición. El nombre SHALL ser obligatorio, sin espacios sobrantes en los extremos y de hasta 100 caracteres.

#### Scenario: Cargo nuevo
- **WHEN** HR crea un cargo con un nombre válido
- **THEN** la API responde 201 con el cargo y aparece en la lista

#### Scenario: Nombre inválido
- **WHEN** el nombre está vacío, solo tiene espacios o pasa de 100 caracteres
- **THEN** la API responde 400 y no se crea nada

### Requirement: Nombre único por empresa
Dos cargos de la misma empresa MUST NOT tener el mismo nombre, sin distinguir mayúsculas. Dos empresas SHALL poder tener cargos con el mismo nombre.

#### Scenario: Nombre repetido
- **WHEN** HR crea o renombra un cargo con el nombre de otro cargo de su empresa, con otras mayúsculas
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Dos creaciones simultáneas
- **WHEN** llegan dos peticiones para crear el mismo nombre a la vez
- **THEN** se crea una sola y la otra responde 409

#### Scenario: Otra empresa
- **WHEN** HR de otra empresa crea un cargo con el mismo nombre
- **THEN** la API responde 201

### Requirement: Renombrar y eliminar cargos
La API SHALL permitir a HR renombrar y eliminar un cargo de su empresa. Un cargo en uso MUST NOT poder eliminarse. Un cargo de otra empresa y uno que no existe MUST dar el mismo 404.

#### Scenario: Renombrar
- **WHEN** HR renombra un cargo con un nombre válido y libre
- **THEN** la API responde 204 y la lista muestra el nombre nuevo

#### Scenario: Eliminar
- **WHEN** HR elimina un cargo de su empresa
- **THEN** la API responde 204 y el cargo deja de aparecer

#### Scenario: Cargo en uso
- **WHEN** HR elimina un cargo que tiene algún empleado activo
- **THEN** la API responde 409, la pantalla explica el motivo y el cargo se conserva

#### Scenario: Cargo de quienes están de baja
- **WHEN** HR elimina un cargo que solo tuvieron personas hoy de baja
- **THEN** la API responde 204 y sus historiales siguen mostrando el nombre

#### Scenario: Cargo ajeno o inexistente
- **WHEN** HR renombra o elimina un cargo de otra empresa o uno que no existe
- **THEN** la API responde 404 en ambos casos y no cambia nada

### Requirement: Acceso solo para HR
Solo el rol HR SHALL acceder a los cargos, con la política `Hr` en la API y en la web.

#### Scenario: Otros roles
- **WHEN** un Company Admin, Manager, Employee o Platform Admin llama a `/positions`
- **THEN** recibe 403, y sin sesión 401

### Requirement: Pantalla de cargos
La web SHALL ofrecer `/positions` solo a HR, con la entrada «Cargos» en el menú, la lista de cargos, formularios para crear y renombrar, y una confirmación antes de eliminar. Cada rechazo de la API SHALL explicarse con su motivo. La pantalla MUST cumplir `web-appearance` en 1920 y 390 píxeles.

#### Scenario: HR abre la pantalla
- **WHEN** HR abre `/positions`
- **THEN** ve los cargos de su empresa y los formularios

#### Scenario: Nombre repetido en la pantalla
- **WHEN** HR crea un cargo con un nombre que ya existe
- **THEN** la pantalla indica que el nombre ya existe

#### Scenario: Eliminar con confirmación
- **WHEN** HR pulsa «Eliminar» en un cargo
- **THEN** llega a una confirmación y solo su botón elimina

#### Scenario: Otro rol
- **WHEN** otro rol abre `/positions`
- **THEN** no la ve y no aparece «Cargos» en su menú

### Requirement: Caracteres del nombre de cargo
El nombre de un cargo MUST NOT contener caracteres de control ni caracteres Unicode incompletos, y SHALL guardarse en forma compuesta (NFC), de modo que dos formas de escribir una tilde cuenten como el mismo nombre. El límite de 100 caracteres se mide sobre la forma compuesta.

#### Scenario: Carácter de control
- **WHEN** HR crea o renombra un cargo con un carácter de control dentro del nombre
- **THEN** la API responde 400 y no cambia nada

#### Scenario: Tilde escrita de otra forma
- **WHEN** HR repite un nombre que solo difiere en cómo se codifica una tilde
- **THEN** la API responde 409
