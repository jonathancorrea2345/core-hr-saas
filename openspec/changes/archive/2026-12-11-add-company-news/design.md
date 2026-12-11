# Design

## Context

El sistema ya guarda una imagen por empleado (`employee_photos`, validada por contenido, en la base de datos) y ya tiene la política `CompanyAdmin`, la de cuenta de empresa (los cuatro roles) y las pantallas de confirmación para eliminar (`DeleteDepartment`, `AnonymizeEmployee`). No hay noticias ni ningún texto con enlaces. Ver proposal.md.

## Goals / Non-Goals

**Goals:**
- Que el Company Admin publique, edite y elimine noticias con una imagen opcional, y que toda la empresa las lea.
- Que las noticias queden aisladas por empresa como cualquier otro dato, sin infraestructura nueva.
- Que los enlaces del texto funcionen sin abrir la puerta a HTML ni a esquemas peligrosos.

**Non-Goals:**
- Borradores, programación, varias imágenes, formato enriquecido, comentarios, avisos por correo, categorías, lecturas.

## Decisions

**1. Dos tablas.** `news_items` (`id`, `tenant_id`, `title`, `body`, `created_at`, `updated_at`, `version`) y `news_images` (`news_id` como clave primaria con clave foránea compuesta a `news_items` y borrado en cascada, `tenant_id`, `content_type`, `data` en `bytea`). La imagen va aparte, como la foto, para que ninguna lista cargue bytes por accidente. Ambas con filtro de consulta de EF Core y política de Row-Level Security por `tenant_id`; la migración concede a `corehr_app` solo `SELECT`, `INSERT`, `UPDATE` y `DELETE`.

**2. Quién escribe y quién lee.** Escribir (`POST /news`, `PUT /news/{id}`, `DELETE /news/{id}`, `PUT` y `DELETE /news/{id}/image`) usa la política `CompanyAdmin`. Leer (`GET /news`, `GET /news/{id}`, `GET /news/{id}/image`) usa la política de cuenta de empresa. La empresa sale siempre de la cuenta. Una noticia de otra empresa responde 404 por el filtro y la política, sin distinguirla de una que no existe.

**3. Versión para editar.** `GET /news/{id}` entrega la versión y `PUT` la exige, con 409 si cambió, igual que los empleados. Sin versión, dos administradores se pisarían sin saberlo. Poner o quitar la imagen no pide versión: es un reemplazo completo y no pisa el texto.

**4. La imagen reutiliza la validación de la foto.** La comprobación por firma (JPEG y PNG) que hoy vive en `EmployeePhoto` se extrae a una pieza compartida que recibe el tamaño máximo (500 KB la foto, 1 MB la noticia); el comportamiento de la foto no cambia y sus pruebas lo comprueban. El cuerpo de la petición es la imagen misma, se rechaza antes de leer si `Content-Length` pasa del límite y se lee con tope, como `PUT /me/photo`. No se admite SVG ni se reprocesa la imagen; se sirve con su tipo, `nosniff` y un `ETag`.

**5. Texto plano; los enlaces los pone la web.** La API guarda el texto tal cual, sin interpretarlo. La web lo escapa siempre (Razor lo hace por defecto, sin `MarkupString`) y, al mostrarlo, parte el texto por direcciones que empiezan por `http://` o `https://` y las pinta como `<a href rel="noopener noreferrer nofollow" target="_blank">`. Los saltos de línea se conservan con CSS (`white-space: pre-wrap`). Solo esos dos esquemas se enlazan, así que `javascript:` o `data:` quedan como texto. La dirección se valida con `Uri.TryCreate` y se descarta si no es absoluta, y su texto visible se muestra sin acortar para que se vea a dónde lleva. Alternativa descartada: Markdown o HTML permitido, que exigen un sanitizador.

**6. Sin borradores: publicar es guardar.** `created_at` ordena la lista, la más nueva primero, en páginas de 20 como las demás listas. La lista trae el comienzo del texto (unos 200 caracteres) para no mandar el texto completo de 20 noticias.

**7. Auditoría sin contenido.** Tres acciones nuevas (`news.created`, `news.edited`, `news.deleted`) con la cuenta, el momento y la noticia en `SubjectId`; nunca título, texto ni imagen, como la foto. Una acción rechazada no registra nada.

**8. La web sirve la imagen.** Como con la foto, una ruta de la web (`/news/{id}/image`) pide la imagen a la API con la sesión del usuario y la devuelve con `Cache-Control: private` y `ETag`. La subida va en el formulario `multipart` de crear y editar (con protección antifalsificación) y la web la reenvía a la API en una segunda llamada, después de guardar el texto. Si esa segunda llamada falla, la noticia ya existe sin imagen: la pantalla se lo dice y deja reintentar desde editar. Es el costo de no inventar un formato que mezcle texto e imagen en una sola petición.

**9. Pantallas.** `/news` (lista, para toda cuenta de empresa), `/news/{id}` (lectura), `/news/new` y `/news/{id}/edit` (Company Admin, formulario plano de servidor que conserva lo escrito y mantiene el formulario enviado en pantalla aunque el registro haya cambiado), `/news/{id}/delete` (confirmación). Sin JavaScript. Enlace «Noticias» en el menú de toda cuenta de empresa.

## Risks / Trade-offs

- Un enlace publicado por el administrador puede llevar a un sitio malicioso. Es contenido de la propia empresa, escrito por su administrador; se mitiga mostrando la dirección completa y con `noopener noreferrer`. No se revisa a dónde apunta.
- Hasta 1 MB por noticia en la base: con una noticia diaria son unos 365 MB al año por empresa. Aceptable para un MVP; si pesa, se pasa a un almacén de archivos detrás de la misma ruta.
- Texto e imagen se guardan en dos llamadas desde la web, así que puede quedar una noticia sin la imagen elegida. Se avisa y se corrige desde editar.
- Eliminar es definitivo y no hay papelera. La pantalla de confirmación es la única protección.
- Una noticia no es dato personal del empleado, así que no entra en la exportación ni en la anonimización (NFR-04). El texto libre podría mencionar a alguien: no se analiza.
