# Tasks

## 1. Datos y API

- [x] 1.1 Tabla `employee_photos` con `tenant_id`, filtro de consulta, Row-Level Security, permisos mínimos para `corehr_app` y una foto por empleado; `PUT /me/photo` y `DELETE /me/photo` con validación por contenido (JPEG o PNG, hasta 500 KB, 400 y 413) y auditoría `employee.photo_changed` y `employee.photo_removed`; verificar con pruebas de integración contra PostgreSQL real (poner, cambiar, quitar, tipo no admitido incluido un archivo de texto llamado `.png`, tamaño, cuenta sin vínculo, 403 y 401, aislamiento entre empresas, auditoría sin contenido)
- [x] 1.2 `GET /employees/{id}/photo` (404 sin foto, de otra empresa o de quien se fue; `nosniff` y `ETag`) e indicador `HasPhoto` en `GET /org-chart` sin traer los bytes; verificar con pruebas de integración, incluida la respuesta del organigrama con 5.000 empleados con foto en menos de 2 segundos

## 2. Web

- [x] 2.1 Ruta de la web que sirve la imagen con caché privada y `ETag`, y la foto con subida y quitado en «Mi perfil», con textos en español e inglés y los rechazos de la API; verificar con pruebas de la web y en el navegador a 1920 y 390 px
- [x] 2.2 Organigrama dibujado: tarjetas con foto o iniciales, líneas entre jefe y reportes, nodos que se abren y cierran, búsqueda que poda, y el dibujo desplazándose dentro de su cuadro; verificar con pruebas de la web y en el navegador a 1920 y 390 px, con 5.000 empleados, parte de ellos con foto, y un nivel de muchos hermanos

## 3. Recorrido y cierre

- [ ] 3.1 Recorrido de extremo a extremo de la foto y del organigrama dibujado, y comprobación a 390 px; verificar que pasa dos veces contra Compose
- [ ] 3.2 Actualizar `README.md` y `docs/design.md` (entrega 5B; anotar la foto como dato personal para NFR-04); verificar con `npx openspec validate --all --strict`
