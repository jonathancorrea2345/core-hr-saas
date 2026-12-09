# Tasks

## 1. API

- [x] 1.1 `GET /org-chart` con respuesta mínima y política de cuenta de empresa; verificar con pruebas de integración (activos, quien se fue, sin datos personales, los cuatro roles, cuenta sin vínculo, otra empresa, 403 y 401, rendimiento con 5.000 empleados)

## 2. Web

- [x] 2.1 Pantalla «Organigrama» con nodos expandibles, búsqueda y entrada de menú para los cuatro roles, más `docs/design.md`; verificar con pruebas de la web y en el navegador a 1920 y 390 px, con 5.000 empleados incluidos

## 3. Recorrido y cierre

- [x] 3.1 Recorrido de extremo a extremo del organigrama y comprobación a 390 px; verificar que pasa dos veces contra Compose
- [x] 3.2 Actualizar `README.md` y `docs/design.md`; verificar con `npx openspec validate --all --strict`
