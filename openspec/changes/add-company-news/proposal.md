# Proposal

## Why

La empresa no tiene un lugar dentro del sistema para comunicar novedades a sus empleados. Se pidió un módulo de noticias: el administrador de la empresa las publica y todas las personas de la empresa las leen.

## What Changes

- El Company Admin crea, edita y elimina noticias de su empresa. Cada noticia tiene un título, un texto y, opcionalmente, una imagen.
- HR, Manager y Employee solo las ven. Nadie de otra empresa las ve, y el Platform Admin no accede.
- Una noticia lleva como máximo una imagen (portada), JPEG o PNG de hasta 1 MB, validada por su contenido como la foto del empleado.
- El texto puede incluir enlaces (por ejemplo, una encuesta de Google): las direcciones `http://` y `https://` del texto se muestran como enlaces. El texto sigue siendo texto plano; no se admite HTML.
- Una noticia se publica al guardarse (no hay borradores ni fecha de publicación) y se lista de la más nueva a la más antigua.
- Eliminar es definitivo y borra también su imagen.
- La auditoría registra quién creó, editó o eliminó una noticia y cuándo, sin guardar su contenido.

Supuestos (a confirmar al revisar):
- Solo el Company Admin escribe; HR no, porque el pedido nombra al administrador de la empresa.
- Editar exige la versión consultada, como los demás formularios del sistema, para no pisar el cambio de otro administrador.
- Límites: título de hasta 120 caracteres y texto de hasta 5.000.
- La imagen admite hasta 1 MB, el doble que la foto del empleado, porque una portada pesa más que un retrato.

Fuera de este cambio: borradores y programación de la publicación, varias imágenes o imágenes dentro del texto, formato enriquecido (negritas, listas), comentarios o «me gusta», avisos por correo, noticias fijadas o destacadas, categorías, y saber quién las leyó.

## Capabilities

### New Capabilities
- `company-news`: noticias de la empresa, escritas por su administrador y leídas por todas sus cuentas.

### Modified Capabilities
- `audit-log`: la creación, edición y eliminación de noticias se auditan.
- `end-to-end-tests`: recorrido de las noticias.

## Impact

Una migración con dos tablas nuevas (`news_items` y `news_images`), con `tenant_id`, filtro de consulta, Row-Level Security y permisos mínimos para `corehr_app`: es el punto de mayor riesgo porque toca el aislamiento entre empresas. Rutas nuevas de lectura para toda cuenta de empresa y de escritura solo para el Company Admin (autorización), y subida de archivos (validación por contenido). En la web, una lista, una pantalla de lectura, formularios de crear y editar, una confirmación para eliminar y la ruta que sirve la imagen, más un enlace «Noticias» en el menú. No cambia ninguna ruta ni respuesta existente. Requiere `/code-review` y `/security-review` (aislamiento entre empresas, autorización, permisos de base de datos y archivos subidos).
