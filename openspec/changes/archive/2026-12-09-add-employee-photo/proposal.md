# Proposal

## Why

El organigrama de la entrega 5 es una lista en árbol con nombre y cargo. Se pidió que se vea como un organigrama de verdad, con tarjetas unidas por líneas y la foto de cada persona. Para eso falta que el empleado pueda tener una foto, y hoy el sistema no guarda ningún archivo ni la menciona en los requisitos.

## What Changes

- El Employee sube su propia foto desde «Mi perfil», la cambia y la quita. Se acepta JPEG o PNG de hasta 500 KB; la API valida el tipo por el contenido del archivo y no por el nombre.
- La foto se guarda en la base de datos, en una tabla propia con `tenant_id`, filtro de consulta de EF Core y política de filas, igual que el resto de las tablas de empresa. No hay servicio ni volumen nuevos.
- Cualquier cuenta de la empresa puede ver las fotos de su empresa, porque el organigrama las muestra a los cuatro roles. `GET /org-chart` suma a cada nodo un indicador de si la persona tiene foto, sin traer los bytes.
- El organigrama de la web pasa de lista en árbol a un dibujo: una tarjeta por persona, con su foto (o sus iniciales si no tiene), nombre y cargo, unida por líneas a su jefe, con la raíz arriba y los reportes debajo. Los nodos con reportes siguen expandiéndose y contrayéndose, la búsqueda sigue abriendo el camino y ahora oculta las ramas sin coincidencia, y el dibujo se desplaza de lado dentro de su propio cuadro sin desbordar la página.
- La auditoría registra que la foto se cambió o se quitó, nunca su contenido.

Supuesto: solo el propio empleado sube su foto. HR no la sube por él: HR edita datos laborales y no el contacto del empleado, y una foto es del mismo orden. Si se necesita, se agrega después.

Fuera de este cambio: recortar o girar la imagen en el navegador, otros formatos (GIF, WebP, SVG), fotos en la lista de empleados, en «Mi equipo» o en la ficha de HR, exportar o imprimir el organigrama, y que HR suba o quite la foto de otro. La exportación y la anonimización de datos personales (NFR-04) y la importación CSV siguen siendo entregas aparte; la foto queda anotada como dato personal que NFR-04 deberá incluir.

## Capabilities

### New Capabilities
- `employee-photo`: foto del empleado, subida por él mismo y visible para la empresa.

### Modified Capabilities
- `org-chart`: los nodos indican si tienen foto, y la pantalla pasa a ser un dibujo de tarjetas y líneas.
- `audit-log`: el cambio y la baja de la foto se auditan.
- `end-to-end-tests`: recorrido de la foto y del dibujo.

## Impact

Una migración con una tabla nueva, con RLS y permisos mínimos para `corehr_app` (es el cambio de mayor riesgo: toca aislamiento entre empresas). Rutas nuevas para subir, quitar y leer la foto, y un campo nuevo en la respuesta del organigrama (se agrega, no se cambia ninguno existente). En la web, un formulario de subida en «Mi perfil», la entrega de la imagen y el nuevo dibujo. Una foto es dato personal: queda visible para toda la empresa, que es lo que pide un organigrama con fotos. Requiere `/code-review` y `/security-review` (aislamiento entre empresas, validación de archivos y permisos de base de datos).
