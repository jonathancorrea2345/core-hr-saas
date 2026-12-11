# employee-import Specification

## Purpose

Permite a HR cargar muchos empleados a la vez desde un archivo CSV, con las mismas validaciones que el alta individual, informando los errores por fila y sin importar nada si alguna fila falla.

## Requirements
### Requirement: Plantilla del CSV
La API SHALL entregar a HR una plantilla CSV descargable (`GET /employees/import/template`) con la fila de encabezados: `first_name`, `last_name`, `document_type`, `document_number`, `work_email`, `hire_date`, `position`, `department`, `manager_email`, `phone`, `personal_email` y `address`. Las columnas `manager_email`, `phone`, `personal_email` y `address` MUST ser opcionales; las demás, obligatorias. Las fechas SHALL escribirse como `AAAA-MM-DD`.

#### Scenario: Descargar la plantilla
- **WHEN** HR pide la plantilla
- **THEN** la API responde 200 con un CSV que solo contiene los encabezados, en ese orden

#### Scenario: Plantilla sin permiso
- **WHEN** quien no es HR pide la plantilla
- **THEN** la API responde 403

### Requirement: Importar empleados
La API SHALL permitir a HR subir un CSV (`POST /employees/import`) y crear con él los empleados de su empresa. La empresa MUST salir de la cuenta autenticada, nunca del archivo. Cada fila SHALL pasar las mismas validaciones que el alta de un empleado: obligatorios, formato y largo de los textos, y unicidad del documento y del correo laboral dentro de la empresa. Departamento, cargo y tipo de documento MUST existir en la empresa y se comparan por nombre sin distinguir mayúsculas ni tildes.

#### Scenario: Archivo válido
- **WHEN** HR sube un CSV con 3 filas válidas
- **THEN** la API responde 200 con la cantidad importada, los 3 empleados aparecen en la lista y cada uno tiene su historial inicial y su entrada de auditoría

#### Scenario: Referencia que no existe
- **WHEN** una fila nombra un cargo, un departamento o un tipo de documento que no existe en la empresa
- **THEN** esa fila se informa como error y no se importa nada

#### Scenario: Nombres que solo difieren en tildes
- **WHEN** existen los cargos «Técnico» y «Tecnico» y una fila nombra «TÉCNICO»
- **THEN** se usa «Técnico», el escrito exactamente así sin distinguir mayúsculas

#### Scenario: Departamento ambiguo
- **WHEN** una fila nombra un departamento cuyo nombre coincide con más de uno de la empresa
- **THEN** esa fila se informa como error de departamento ambiguo y no se importa nada

#### Scenario: Nombre ambiguo por tildes
- **WHEN** existen los cargos «Técnico» y «Tecnico» y una fila nombra «Técnicó», que no está escrito como ninguno
- **THEN** esa fila se informa como error de nombre ambiguo y no se importa nada; lo mismo vale para departamentos y tipos de documento

#### Scenario: Documento o correo ya usado
- **WHEN** una fila repite el documento o el correo laboral de un empleado que ya existe
- **THEN** esa fila se informa como error de duplicado y no se importa nada

### Requirement: Todo o nada
La importación MUST ser atómica: si alguna fila falla, no se crea ningún empleado, no se vincula ninguna cuenta ni se registra auditoría. La respuesta SHALL ser 400 y listar todos los errores del archivo, no solo el primero, cada uno con el número de fila (la primera fila de datos es la 2), la columna y el motivo.

#### Scenario: Una fila inválida entre varias válidas
- **WHEN** HR sube un CSV de 5 filas donde la fila 4 tiene un correo laboral sin formato válido
- **THEN** la API responde 400 con un error en la fila 4 y columna `work_email`, y ningún empleado nuevo existe

#### Scenario: Varios errores a la vez
- **WHEN** las filas 2 y 5 tienen errores distintos
- **THEN** la respuesta lista ambos, ordenados por fila

#### Scenario: Repetidos dentro del archivo
- **WHEN** dos filas del archivo tienen el mismo documento o el mismo correo laboral
- **THEN** ambas se informan como duplicadas dentro del archivo y no se importa nada

#### Scenario: Cambio simultáneo
- **WHEN** las filas son válidas pero algo cambia en la empresa en el mismo momento y la base rechaza guardarlas
- **THEN** la API responde 409 y no importa nada

### Requirement: Jefes en el archivo
La columna `manager_email` SHALL referirse al correo laboral de un jefe activo de la empresa o que viene en otra fila del mismo archivo, en cualquier orden. Se MUST rechazar la autoasignación y las líneas de reporte circulares, incluidas las que cruzan empleados existentes y filas del archivo.

#### Scenario: Jefe en el mismo archivo
- **WHEN** la fila 2 tiene como jefe al correo de la fila 5
- **THEN** ambos se importan y el empleado de la fila 2 queda con ese jefe

#### Scenario: Jefe desconocido
- **WHEN** `manager_email` no corresponde a ningún empleado existente ni a ninguna fila
- **THEN** esa fila se informa como error de jefe y no se importa nada

#### Scenario: Jefe que ya no está
- **WHEN** `manager_email` es el correo de un empleado dado de baja
- **THEN** esa fila se informa como error de jefe y no se importa nada

#### Scenario: Ciclo
- **WHEN** la fila 2 tiene como jefe a la fila 3 y la fila 3 a la fila 2, o una fila se tiene a sí misma como jefe
- **THEN** las filas implicadas se informan como línea de reporte circular y no se importa nada

### Requirement: Formato y tamaño del archivo
El archivo MUST ser CSV en UTF-8, con separador coma, texto entre comillas dobles cuando lo necesite y encabezados exactos. La API SHALL aceptar el BOM de UTF-8 y los saltos de línea de Windows o Unix. El archivo MUST tener como máximo 1 MB y 1.000 filas de datos, y al menos una. Un archivo que no cumple esto SHALL rechazarse sin importar nada, con 413 si pesa más de 1 MB y con 400 en los demás casos, y las filas completamente en blanco SHALL ignorarse.

#### Scenario: Encabezados incorrectos
- **WHEN** falta un encabezado de la plantilla o hay uno desconocido
- **THEN** la API responde 400 indicando el encabezado y no importa nada

#### Scenario: Archivo vacío o demasiado grande
- **WHEN** el archivo no tiene filas de datos, pasa de 1.000 filas o pesa más de 1 MB
- **THEN** la API responde 400 (413 si pesa más de 1 MB) y no importa nada

#### Scenario: Valores peligrosos para una hoja de cálculo
- **WHEN** una celda empieza por `=`, `+`, `-` o `@` en un campo de texto libre
- **THEN** se guarda tal cual, como el alta individual, y la plantilla no contiene fórmulas

### Requirement: Acceso solo para HR
La plantilla y la importación SHALL ser accesibles solo para HR de la empresa. Otro rol, una cuenta sin sesión y el Platform Admin MUST recibir 403 o 401 sin que se lea el archivo. La importación MUST NOT poder tocar datos de otra empresa.

#### Scenario: Rol sin permiso
- **WHEN** un Manager o un Employee sube un CSV
- **THEN** la API responde 403 y no se crea nada

#### Scenario: Sin sesión
- **WHEN** alguien sin sesión sube un CSV
- **THEN** la API responde 401

#### Scenario: Aislamiento entre empresas
- **WHEN** HR de una empresa importa un correo laboral que otra empresa ya usa
- **THEN** la fila es válida, porque la unicidad es por empresa

### Requirement: Pantalla de importación
La web SHALL ofrecer a HR la pantalla «Importar empleados» (`/employees/import`), en español e inglés, con un enlace para descargar la plantilla, la elección del archivo y el resultado. Si la importación tiene éxito SHALL decir cuántos empleados se importaron; si falla, SHALL mostrar los errores en una tabla con fila, columna y motivo, y decir que no se importó nada.

#### Scenario: Importación correcta
- **WHEN** HR sube un CSV válido de 3 filas
- **THEN** la pantalla dice que se importaron 3 empleados

#### Scenario: Importación con errores
- **WHEN** HR sube un CSV con errores en las filas 3 y 7
- **THEN** la pantalla muestra una tabla con esos dos errores y dice que no se importó nada

### Requirement: Acceso y adaptación de la pantalla
Solo HR SHALL ver el enlace del menú y poder abrir la pantalla. La pantalla MUST usarse sin desbordar la página en 390 px, desplazando la tabla de errores dentro de su propio marco.

#### Scenario: Otro rol
- **WHEN** un Manager abre `/employees/import`
- **THEN** la web lo lleva a la página de no encontrado y el menú no muestra el enlace

#### Scenario: Pantalla estrecha
- **WHEN** HR ve una tabla de errores en un teléfono de 390 px
- **THEN** la tabla se desplaza dentro de su marco y la página no desborda

### Requirement: Auditoría de la importación
Cada empleado importado SHALL registrar la misma entrada de auditoría que un alta individual (quién, cuándo y qué), hecha por la cuenta de HR que importó. Una importación rechazada MUST NOT dejar rastro en la auditoría. El contenido del archivo MUST NOT guardarse.

#### Scenario: Auditoría de lo importado
- **WHEN** HR importa 3 empleados
- **THEN** hay 3 entradas de alta de empleado hechas por esa cuenta

#### Scenario: Importación rechazada
- **WHEN** la importación falla por una fila inválida
- **THEN** no se agrega ninguna entrada de auditoría
