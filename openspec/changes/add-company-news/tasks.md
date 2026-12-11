# Tasks

## 1. Datos y API

- [x] 1.1 Tablas `news_items` y `news_images` con `tenant_id`, filtro de consulta, Row-Level Security y permisos mínimos para `corehr_app`; `POST`, `PUT` (con versión) y `DELETE /news` solo para el Company Admin, `GET /news` (páginas de 20, la más nueva primero) y `GET /news/{id}` para toda cuenta de empresa, y auditoría `news.created`, `news.edited` y `news.deleted` sin contenido; verificar con pruebas de integración contra PostgreSQL real (crear, editar, versión vieja, límites, eliminar, 403 por rol, 401, 404 de otra empresa, aislamiento con `corehr_app`, auditoría sin contenido)
- [x] 1.2 Imagen de la noticia: `PUT` y `DELETE /news/{id}/image` solo para el Company Admin y `GET /news/{id}/image` para toda cuenta de empresa (`nosniff` y `ETag`), con la validación por contenido de la foto extraída a una pieza compartida con tope de 1 MB (400 y 413); verificar con pruebas de integración (poner, cambiar, quitar, archivo de texto llamado `.png`, tamaño, permisos, otra empresa, borrado de la imagen al eliminar la noticia) y con las pruebas de la foto sin cambios

## 2. Web

- [ ] 2.1 «Noticias» en el menú, lista y lectura con la imagen, los enlaces `http://` y `https://` del texto (sin HTML ni otros esquemas) y la ruta de la web que sirve la imagen con caché privada y `ETag`, en español e inglés; verificar con pruebas de la web (incluido el texto con `<script>` y `javascript:`) y en el navegador a 1920 y 390 px
- [ ] 2.2 Crear, editar y eliminar para el Company Admin, con subida y quitado de la imagen, rechazos explicados sin perder lo escrito, envío tardío explicado y confirmación para eliminar; verificar con pruebas de la web (incluida la cuenta de otro rol sin esas opciones) y en el navegador a 1920 y 390 px

## 3. Recorrido y cierre

- [ ] 3.1 Recorrido de extremo a extremo de publicar, leer como Employee, editar y eliminar, y comprobación a 390 px; verificar que pasa dos veces contra Compose
- [ ] 3.2 Actualizar `docs/requirements.md` (módulo de noticias), `docs/design.md` y `README.md` (entrega 8); verificar con `npx openspec validate --all --strict`
- [ ] 3.3 Noticias demo: la carga de datos demo crea de 2 a 4 noticias en cada empresa ficticia (una con enlace `https://` y una con imagen), solo en una empresa sin noticias, sin duplicar al repetir y sin tocar lo que el Company Admin editó o eliminó; verificar con pruebas de la carga contra PostgreSQL real (primer arranque, segundo arranque, arranques simultáneos) y viendo las noticias en el navegador
