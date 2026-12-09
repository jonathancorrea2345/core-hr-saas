# Design

## Context

Los empleados ya tienen jefe directo (`manager_id`), estado activo o de baja y cargo. Quien se va deja de tener jefe y sus reportes pasan a otra persona, así que todo jefe de un empleado activo está activo. Las rutas de empleados son de HR y las de equipo y perfil son por vínculo con la cuenta; el organigrama no depende del vínculo. Ver proposal.md.

## Goals / Non-Goals

**Goals:**
- Que cualquier cuenta de la empresa vea la estructura completa, con nombre y cargo, y nada más.
- Que responda en menos de 2 segundos con 5.000 empleados (NFR-07), también en el teléfono.

**Non-Goals:**
- Dibujo gráfico, exportación, fotos, historial, bajas, vistas por departamento.
- Datos personales o de contacto en el organigrama.

## Decisions

**1. Una ruta de lista plana, el árbol lo arma la web.** `GET /org-chart` devuelve los activos como `(id, managerId, firstName, lastName, positionName)`. La API no recorre ni anida nada: un `SELECT` con el cargo unido, dentro de la empresa por el filtro y la política de filas. Alternativa descartada: devolver el árbol anidado, que obliga a decidir una profundidad y a recorrer la jerarquía en el servidor para algo que la web hace en memoria con un diccionario.

**2. Respuesta propia, mínima.** `OrgChartNodeResponse` declara solo esos campos. No se reutiliza `TeamMemberResponse` ni `EmployeeResponse`: el organigrama se abre a más cuentas que el equipo, y un campo de más viajaría a todas.

**3. Política propia de «cuenta de empresa».** Company Admin, HR, Manager y Employee; el Platform Admin recibe 403 y sin sesión 401. No se mira el vínculo con un empleado: una cuenta sin vínculo también ve el organigrama, porque lo que ve no depende de quién es.

**4. Expandir y contraer con `<details>`.** La web es de renderizado estático en servidor, y los elementos `details` anidados se expanden sin JavaScript y funcionan igual en escritorio y teléfono. Las raíces vienen abiertas y el resto cerrado. Alternativa descartada: componentes interactivos de Blazor, que traen un circuito por usuario solo para abrir y cerrar nodos.

**5. Búsqueda por la dirección.** `?q=` filtra en la web, sin acento ni mayúsculas, y abre cada ancestro de cada coincidencia, que se marca. No hay coincidencias: se dice. Se hace en la web porque ya tiene toda la lista y `Web` solo referencia `Contracts`, no `Domain`.

**6. Defensa ante datos raros.** Al armar el árbol, quien tiene un jefe que no está en la lista se trata como raíz, y cada nodo se visita una sola vez, así que un ciclo que se hubiera colado en los datos no cuelga la página.

## Risks / Trade-offs

- 5.000 `details` en una página son muchos nodos, aunque cerrados. Se verifica con 5.000 empleados en la API y con la pantalla en el navegador; si pesa, se carga solo hasta el nivel abierto.
- Un Employee ve el nombre y el cargo de todos. Es lo que pide el requisito y es lo único que ve: sin correo, documento ni contacto.
- Quien tiene un nombre muy largo o muchos niveles de indentación puede desbordar la pantalla estrecha; se revisa a 390 px.
