# Tasks

## 1. Tablas y roles

- [ ] 1.1 Mostrar el rol traducido en `/users` y en `/account`, con una sola función de claves de texto y el texto nuevo `RolePlatformAdmin` en español e inglés. Se verifica con pruebas web escritas antes (RED): el rol traducido en cada idioma, y que no aparezca `CompanyAdmin`, `Hr`, `Manager`, `Employee` ni `PlatformAdmin`.
- [ ] 1.2 Estilar las tablas: reglas `data-table`, `table-scroll` y `row-actions` en `app.css`, y envolver las tablas y las acciones de `/users` y `/companies`. Se verifica con una prueba de las clases en el marcado, la suite web completa en verde y una captura en navegador de ambas pantallas en 1920 px sin contenido fuera de la tarjeta.

## 2. Departamentos, formularios y enlaces

- [ ] 2.1 Presentar `/departments` como árbol: título, sangría por nivel y una fila ordenada por departamento, sin cambiar rutas ni nombres de campo. Se verifica con la suite de `DepartmentsPageTests` sin cambios en verde y una captura del árbol con tres niveles.
- [ ] 2.2 Unificar selectores y enlaces en `app.css`, agregar la clase `danger` al botón de confirmar de `DeactivateUser` y `DeleteDepartment`, y rehacer `NotFound` con tarjeta y enlace «Volver al inicio» (texto nuevo `BackToHome`). Se verifica con pruebas de la clase `danger` y del enlace a `/` en la página «no encontrada», y capturas de `/companies/new`, `/company` y las dos confirmaciones.

## 3. Pantalla estrecha y cierre

- [ ] 3.1 Hacer que el menú pase a varias líneas sin superponerse y que las tablas se desplacen dentro de su tarjeta a 390 px. Se verifica con capturas de `/users`, `/companies` y `/departments` en 390 px: menú legible y sin desplazamiento horizontal de la página.
- [ ] 3.2 Recorrer en Compose todas las pantallas de los tres roles en 1920 px y 390 px, anotar el resultado en `docs/design.md` con los riesgos aceptados, sincronizar las especificaciones y archivar el cambio. Se verifica con `npx openspec validate --all` y la lista de capturas revisadas.
