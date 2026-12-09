# Design

## Context

El organigrama (`GET /org-chart`, pantalla `/org-chart`) ya entrega a los empleados activos con su jefe, nombre y cargo, y la web arma el árbol con `<details>` anidados. «Mi perfil» (`/me`) es solo para la cuenta vinculada a su empleado. El sistema no guarda archivos. Ver proposal.md.

## Goals / Non-Goals

**Goals:**
- Que el empleado ponga, cambie y quite su foto, y que la empresa la vea en el organigrama.
- Que la foto quede aislada por empresa como cualquier otro dato, sin infraestructura nueva.
- Un organigrama dibujado que se use en teléfono y en escritorio, y que responda en menos de 2 segundos con 5.000 empleados (NFR-07).

**Non-Goals:**
- Edición de imagen, otros formatos, fotos fuera del organigrama y de «Mi perfil», subida por HR.
- Exportación y anonimización de la foto (NFR-04).

## Decisions

**1. La foto vive en la base de datos, en una tabla aparte.** `employee_photos` (`employee_id` como clave primaria con clave foránea compuesta a `employees`, `tenant_id`, `content_type`, `data` en `bytea`, `updated_at`). Con tope de 500 KB, la base lo soporta sin problema y la foto entra en los respaldos, el aislamiento y la futura exportación sin trabajo extra. Alternativa descartada: disco o almacén de archivos, que obliga a un volumen o servicio, a aislar por empresa a mano y a resolver respaldos. Va en tabla aparte, no en `employees`, para que ninguna consulta de empleados cargue bytes por accidente.

**2. Permisos mínimos y aislamiento.** La tabla lleva filtro de consulta de EF Core y política de Row-Level Security por `tenant_id`, y la migración concede a `corehr_app` solo `SELECT`, `INSERT`, `UPDATE` y `DELETE` sobre ella (quitar la foto es un `DELETE`).

**3. Validación por el contenido.** La API acepta `image/jpeg` y `image/png`, hasta 500 KB, y comprueba los primeros bytes del archivo (la firma de JPEG o de PNG) en lugar de confiar en el nombre o en el tipo declarado. Rechaza lo demás con 400 y lo demasiado grande con 413, sin guardar nada. No se acepta SVG, que puede llevar scripts. No se decodifica ni se reprocesa la imagen: se guarda tal cual y se sirve con su tipo y `X-Content-Type-Options: nosniff`.

**4. Quién sube y quién ve.** Subir y quitar son del propio empleado, por su cuenta vinculada (misma política y mismo vínculo que `/me`): `PUT /me/photo` y `DELETE /me/photo`; la empresa y el empleado salen de la cuenta, nunca de la petición. Ver es de cualquier cuenta de la empresa: `GET /employees/{id}/photo` con la política de cuenta de empresa del organigrama, y 404 si no tiene o es de otra empresa (por el filtro y la política, sin distinguir de «no existe»). Quien se fue de la empresa no se sirve: el organigrama no lo muestra.

**5. El organigrama solo avisa que hay foto.** `OrgChartNodeResponse` suma `HasPhoto` (booleano) calculado con una subconsulta de existencia, sin traer `data`. La lista de 5.000 nodos sigue pesando lo mismo. Es un campo agregado: ninguna ruta ni respuesta existente cambia de forma.

**6. La web sirve la imagen, no la API directo.** La web consume la API con la cuenta del usuario y el navegador solo tiene la cookie de la web, así que una ruta de la web (`/photos/{id}`) pide la imagen a la API y la devuelve con su tipo, `Cache-Control: private` y un `ETag`, de modo que el navegador no la vuelva a pedir mientras no cambie. La subida es un formulario `multipart` de «Mi perfil» con protección antifalsificación, que reenvía el archivo a la API. Las imágenes se piden por `<img loading="lazy">`: las 5.000 fotos no se descargan juntas, solo las de tarjetas visibles.

**7. Dibujo con CSS, sin JavaScript.** Se mantienen los `<details>` anidados de la entrega 5: cada tarjeta es el `<summary>` de su nodo y los reportes van en una fila debajo. Las líneas salen de pseudoelementos (`::before` y `::after`): una vertical desde el jefe, una horizontal que une a los hermanos y una vertical corta hacia cada tarjeta. La flecha de abrir y cerrar pasa a ser un indicador en la tarjeta. Alternativa descartada: SVG o canvas calculado en el servidor o con JavaScript, que exigen medir el diseño y rompen con la web estática.

**8. El desplazamiento queda dentro del cuadro.** Un organigrama dibujado es ancho: 50 reportes en una fila miden miles de píxeles. El dibujo vive en un contenedor con `overflow-x: auto`, de modo que la página nunca se desplaza de lado y el cuadro sí, tanto a 390 px como a 1920 px. Las ramas empiezan cerradas, salvo las raíces, para que la primera vista sea corta. Las tarjetas tienen un ancho fijo y el nombre largo se corta con puntos suspensivos.

**9. La búsqueda poda.** Con `?q=` se abre el camino hasta cada coincidencia, que se marca, y se ocultan las ramas que no tienen coincidencia ni descendientes con ella (ya lo hace la entrega 5 con las raíces; ahora también con los hermanos dentro de cada nivel). Sin coincidencias, la pantalla lo dice y no dibuja nada.

**10. Iniciales sin foto.** Quien no tiene foto muestra un círculo con la inicial del nombre y la del apellido. No se genera ninguna imagen: es texto con CSS.

## Risks / Trade-offs

- Toda la empresa ve la foto de todos. Es lo que pide un organigrama con fotos, y la foto es dato personal: queda anotada para NFR-04 (exportación y anonimización). Quien quiera no tener foto, la quita.
- Guardar una imagen sin reprocesarla significa que un archivo con firma válida pero contenido raro se sirve como lo que declara. Se mitiga con `nosniff`, con tipo fijo a JPEG o PNG y sin SVG; no se ejecuta nada en el servidor.
- Hay hasta 500 KB por empleado en la base: con 5.000 empleados son unos 2,5 GB en el peor caso. Es aceptable para un MVP y es la razón de tener tabla aparte y de no mandar nunca los bytes en listas. Si pesa, se pasa a un almacén de archivos detrás de la misma ruta.
- Subir en un formulario multipart de la web duplica el límite de tamaño (web y API). Se valida en los dos, con el mismo valor.
- El dibujo con 5.000 empleados genera muchos nodos aunque estén cerrados. Se verifica con 5.000 empleados y fotos en el navegador a 1920 y 390 px; si pesa, se carga solo hasta el nivel abierto.
- Un nivel con muchos hermanos obliga a desplazarse de lado dentro del cuadro. Es el costo de dibujar un organigrama; la búsqueda lleva directo a la persona.
