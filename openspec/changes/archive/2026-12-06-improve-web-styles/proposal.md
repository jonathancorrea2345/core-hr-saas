# Proposal

## Why

Al recorrer la web en un Chrome real, las pantallas que ya existen funcionan pero varias se ven rotas: las tablas de `/companies` y `/users` tienen las columnas pegadas y la columna de acciones se sale de la tarjeta, el árbol de `/departments` queda pegado al formulario, los roles salen sin traducir (`CompanyAdmin`, `Hr`), los enlaces no se distinguen del texto y en pantalla estrecha el menú se superpone. Las pruebas actuales no lo detectan porque miran el HTML, no cómo se ve. Conviene ordenarlo ahora, antes de que cargos y empleados sumen más pantallas con los mismos defectos.

## What Changes

- Las tablas de `/companies` y `/users` se estilan con una clase que hoy no existe en el CSS (`data-table`): columnas con espacio, encabezados alineados con los datos y acciones de cada fila en una fila ordenada dentro de la tarjeta, con aspecto de botón o de enlace claro.
- `/departments` pasa de una lista de campos sueltos a un árbol legible: título del árbol, sangría por nivel, y una fila por departamento con campo, selector y acciones ordenados.
- Los roles se muestran traducidos en `/users` y en `/account`, con los mismos textos que ya usa el selector de rol.
- Selectores, enlaces y botones se unifican: los selectores tienen el mismo borde y espacio que los campos de texto, los enlaces se distinguen del texto, y las acciones que no se pueden deshacer («Sí, desactivar», «Sí, eliminar») usan un color de advertencia.
- La página «no encontrada» se muestra dentro de una tarjeta y ofrece un enlace para volver al inicio.
- En pantalla estrecha el menú pasa a varias líneas sin superponerse y las tablas se desplazan dentro de su tarjeta sin ensanchar la página.
- El comportamiento no cambia: ninguna ruta, formulario, política ni mensaje de la API se modifica. Solo CSS, marcado y un texto nuevo.

Fuera de alcance: el vaciado del correo tras un login fallido (es comportamiento, no estilo), un menú colapsable con botón (los componentes de menú de MudBlazor necesitan circuito interactivo y la web usa formularios estáticos), el rediseño de la identidad visual y migrar los formularios a componentes MudBlazor.

## Capabilities

### New Capabilities
- `web-appearance`: la presentación de las pantallas de la web: tablas, filas de acciones, selectores, enlaces, acciones peligrosas, roles legibles, página «no encontrada» y pantallas estrechas.

### Modified Capabilities

## Impact

- `src/CoreHr.Web/wwwroot/app.css`: la hoja de estilos propia crece con las reglas de tabla, acciones, selectores, enlaces, árbol y pantallas estrechas.
- `src/CoreHr.Web/Components/Pages`: marcado de `Users`, `Companies`, `Departments`, `DeleteDepartment`, `DeactivateUser`, `Account` y `NotFound`.
- `src/CoreHr.Web/Resources`: un texto nuevo («volver al inicio») y los de los roles que faltan, en español e inglés.
- `tests/CoreHr.Web.Tests`: pruebas de los roles traducidos, de la página «no encontrada» y de las clases de las acciones peligrosas.
- Sin cambios en la API, el dominio, la base de datos ni los contratos.
