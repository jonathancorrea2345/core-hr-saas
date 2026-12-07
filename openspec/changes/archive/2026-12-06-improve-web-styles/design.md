# Design

## Context

Ver `proposal.md` para el motivo. Lo que el código dice hoy:

- Todos los estilos propios están en `src/CoreHr.Web/wwwroot/app.css` (69 líneas). Define `.sign-in-form` (campos y botón) y `.account-data`, pero no `.data-table`, que sí usan las tablas de `/companies` y `/users`: de ahí que se vean sin espacio ni alineación.
- Once páginas usan `.sign-in-form`. La tarjeta, las alertas y la barra son componentes de MudBlazor que funcionan en renderizado estático.
- Los formularios de la web son HTML plano con antiforgery, no componentes interactivos de MudBlazor. Los componentes de entrada y de menú de MudBlazor necesitan un circuito interactivo, que estas páginas no tienen (`[ExcludeFromInteractiveRouting]`).
- La columna de rol de `/users` imprime `@user.Role` y `/account` imprime el valor de la reclamación del token. Los textos traducidos de los cuatro roles que ofrece el selector ya existen (`RoleEmployee`, `RoleManager`, `RoleHr`, `RoleCompanyAdmin`); falta el de `PlatformAdmin`.
- Las pruebas de la web miran el HTML (por ejemplo, localizan un formulario por su `action`); no ven cómo se pinta.

## Goals / Non-Goals

**Goals:**
- Que las pantallas se vean ordenadas en 1920 px y en 390 px.
- Que el cambio sea solo de presentación: mismas rutas, formularios y mensajes.

**Non-Goals:**
- Un menú con botón colapsable: pide un componente interactivo.
- Un tema o una identidad visual nuevos.
- Vaciar o conservar el correo tras un login fallido: es comportamiento y va aparte.

## Decisions

**Estilos propios con clases semánticas, sin componentes interactivos.** Se agregan reglas a `app.css` y clases en el marcado (`data-table`, `table-scroll`, `row-actions`, `department-tree`, `danger`). Alternativa: migrar a `MudTable`, `MudSelect` y `MudTextField`. Se descarta porque necesitan circuito interactivo y obligarían a reescribir los formularios y sus pruebas.

**Las acciones de cada fila van agrupadas en un contenedor `row-actions`.** Es un contenedor flexible que deja los formularios en línea y pasa a otra línea si no caben, en lugar de apilar cada control. La tabla se envuelve en `table-scroll` (desplazamiento horizontal dentro de la tarjeta) para que una tabla ancha no ensanche la página.

**El contenedor del contenido pasa de 600 px a 960 px (`MaxWidth.Medium`).** Lo descubrió la revisión en navegador de la tarea 1.2: en 600 px una fila con selector de rol, «Cambiar» y «Desactivar» no cabe y el correo se parte letra por letra. El cambio afecta a todas las pantallas: las de formulario conservan su ancho de 24 rem, por lo que quedan alineadas a la izquierda de una tarjeta más ancha. Alternativa: ensanchar solo las pantallas con tabla, lo que obliga a que cada página decida el ancho del layout; se descarta por ahora y se vuelve a mirar en la tarea 2.2.

**En pantalla estrecha, una tabla con acciones se apila por fila.** La revisión a 390 px reales de la tarea 1.2 mostró que, con solo desplazamiento horizontal dentro de la tarjeta, las columnas «Estado» y las acciones quedan fuera de vista sin ninguna pista. En la tarea 3.1 cada fila pasa a un bloque con sus datos y acciones visibles; el desplazamiento horizontal queda como último recurso.

**El rol se traduce con un único punto de consulta.** Una función pequeña de la web asigna a cada rol su clave de texto, la usan `/users` y `/account`, y se agrega el texto `RolePlatformAdmin` en español e inglés. Alternativa: traducir en cada página. Se descarta para que el selector y la tabla no vuelvan a divergir.

**El árbol de departamentos usa listas anidadas con sangría por nivel.** El marcado ya es `ul` dentro de `li`; se agrega título de sección, una fila `department-row` por nodo y sangría con borde lateral. No se cambian las rutas ni los nombres de campo.

**La advertencia se marca con una clase `danger` en el botón de confirmar** de `DeactivateUser` y `DeleteDepartment`, y los enlaces del contenido se subrayan con el color primario. Se aplica a `main`, para no tocar la barra de MudBlazor.

**En pantalla estrecha el menú se ajusta por CSS.** Se permite que la barra pase a varias líneas y se reduce el relleno de sus botones; no se agrega un botón de menú. Alternativa: un `details` como menú. Se descarta por ahora: es más marcado nuevo del que este cambio necesita.

**La verificación combina pruebas y revisión en navegador.** Las pruebas cubren lo que sí es observable en el HTML (rol traducido, enlace de vuelta, clase `danger`, contenedores). El resto es visual y se comprueba con capturas reales en 1920 px y 390 px, que quedan anotadas en el cierre.

## Risks / Trade-offs

- [Las reglas sobre la barra de MudBlazor dependen de sus clases internas (`.mud-toolbar`), que pueden cambiar con la versión] → Se limitan a una regla pequeña y comentada, y la revisión en navegador del cierre la cubre.
- [Cambiar el marcado de `Users`, `Companies` y `Departments` puede romper pruebas que lo localizan por su estructura] → Cada tarea corre la suite completa de la web; las pruebas de `/departments` localizan el formulario por su `action`, que no cambia.
- [Un CSS no tiene prueba automática: una regresión visual pasaría las pruebas] → Queda como riesgo aceptado; la revisión con capturas del cierre es la defensa, y la suite e2e acordada para después de la entrega 3 puede sumar comprobaciones visuales.
- [Colores nuevos para la advertencia fuera del tema] → Se usan valores del tema de MudBlazor ya presentes en las alertas, para no introducir una paleta nueva.
