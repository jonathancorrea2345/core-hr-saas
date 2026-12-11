# company-news Specification

## Purpose

Permite al administrador de una empresa publicar noticias, con una imagen opcional y enlaces, para que todas las personas de la empresa las lean, con el mismo aislamiento entre empresas que el resto de los datos.

## Requirements

### Requirement: Publicar y editar noticias
La API SHALL permitir al Company Admin crear una noticia con título (hasta 120 caracteres) y texto (hasta 5.000), y editarla indicando la versión consultada. La empresa MUST salir de la cuenta autenticada, nunca de la petición. Ningún otro rol, el Platform Admin ni quien no inició sesión MUST poder crear, editar ni eliminar.

#### Scenario: Crear
- **WHEN** el Company Admin crea una noticia con título y texto válidos
- **THEN** la API responde 201 con la noticia y su versión, y queda publicada en su empresa

#### Scenario: Título o texto inválido
- **WHEN** el título o el texto están vacíos o pasan el límite
- **THEN** la API responde 400 indicando el campo y no guarda nada

#### Scenario: Editar con la versión vieja
- **WHEN** el Company Admin edita con una versión que ya cambió
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Otros roles
- **WHEN** HR, Manager, Employee, el Platform Admin o alguien sin sesión intentan crear, editar o eliminar
- **THEN** reciben 403, 403, 403, 403 y 401, respectivamente, y no cambia nada

### Requirement: Eliminar una noticia
La API SHALL permitir al Company Admin eliminar una noticia de su empresa. La eliminación MUST ser definitiva y borrar también su imagen.

#### Scenario: Eliminar
- **WHEN** el Company Admin elimina una noticia con imagen
- **THEN** la API responde 204 y la noticia y su imagen dejan de existir; pedirlas responde 404

#### Scenario: De otra empresa
- **WHEN** el Company Admin intenta eliminar o editar una noticia de otra empresa
- **THEN** la API responde 404, igual que si no existiera, y no cambia nada

### Requirement: Leer las noticias
La API SHALL entregar las noticias de la empresa a cualquier cuenta de Company Admin, HR, Manager o Employee, de la más nueva a la más antigua, en páginas de 20, y cada noticia por separado con su texto completo. Nadie MUST ver noticias de otra empresa; el Platform Admin y quien no inició sesión MUST NOT recibirlas.

#### Scenario: Lista
- **WHEN** una cuenta de la empresa pide las noticias
- **THEN** recibe las de su empresa, la más reciente primero, con título, fecha, si tienen imagen y el comienzo del texto

#### Scenario: Una noticia
- **WHEN** una cuenta de la empresa pide una noticia
- **THEN** recibe el título, el texto completo, la fecha y su versión

#### Scenario: Otra empresa
- **WHEN** una cuenta pide una noticia de otra empresa
- **THEN** recibe 404, igual que si no existiera

#### Scenario: Sin permiso
- **WHEN** el Platform Admin o alguien sin sesión pide noticias
- **THEN** recibe 403 y 401, respectivamente

### Requirement: Imagen de la noticia
La API SHALL permitir al Company Admin poner, cambiar y quitar una única imagen por noticia, y a toda cuenta de la empresa verla. Solo JPEG o PNG de hasta 1 MB, verificados por el contenido y no por el nombre ni el tipo declarado: 400 si no lo son o está vacía, 413 si pasa de 1 MB, sin guardar nada.

#### Scenario: Poner y cambiar
- **WHEN** el Company Admin sube un PNG y luego un JPEG a la misma noticia
- **THEN** la API responde 204 las dos veces y queda solo el JPEG

#### Scenario: Quitar
- **WHEN** quita la imagen, tenga o no una
- **THEN** la API responde 204 y la noticia queda sin imagen

#### Scenario: Archivo no admitido
- **WHEN** sube un SVG, un GIF o un archivo de texto llamado `imagen.png`
- **THEN** recibe 400 y no se guarda nada

#### Scenario: Demasiado grande
- **WHEN** sube un JPEG de más de 1 MB
- **THEN** recibe 413 y no se guarda nada

#### Scenario: Ver la imagen
- **WHEN** una cuenta de la empresa pide la imagen de una noticia que la tiene
- **THEN** recibe 200 con la imagen, su tipo, `nosniff` y un `ETag`; sin imagen, o de otra empresa, recibe 404

### Requirement: Almacenamiento aislado
Las noticias y sus imágenes SHALL guardarse con la empresa a la que pertenecen, con filtro de consulta y política de Row-Level Security como el resto de los datos de empresa, y `corehr_app` MUST tener solo los permisos de datos que necesita sobre ellas.

#### Scenario: Aislamiento
- **WHEN** una cuenta de una empresa consulta noticias con la base de datos como `corehr_app`
- **THEN** la base de datos solo le entrega las de su empresa, aunque la consulta no filtre

### Requirement: Texto con enlaces
El texto de una noticia SHALL tratarse como texto plano: ningún marcado HTML MUST interpretarse. La web SHALL mostrar como enlace cada dirección que empiece por `http://` o `https://`, que abre en una pestaña nueva sin enviar datos del sistema al sitio de destino. Ningún otro esquema (como `javascript:`) MUST convertirse en enlace.

#### Scenario: Encuesta
- **WHEN** el texto contiene `https://forms.gle/abc123`
- **THEN** la web lo muestra como un enlace a esa dirección

#### Scenario: Marcado y otros esquemas
- **WHEN** el texto contiene `<script>alert(1)</script>` y `javascript:alert(1)`
- **THEN** la web los muestra como texto, sin ejecutarlos ni enlazarlos

### Requirement: Pantallas de noticias
La web SHALL ofrecer a toda cuenta de empresa «Noticias» en el menú, con la lista y la lectura de cada noticia, en español e inglés. Solo al Company Admin SHALL ofrecer crear, editar y eliminar, este último con una pantalla de confirmación; MUST explicar cada rechazo de la API sin perder lo escrito, y funcionar en pantalla estrecha.

#### Scenario: Leer
- **WHEN** un Employee abre «Noticias» y una noticia
- **THEN** ve la lista, la noticia con su imagen y sus enlaces, y ninguna opción de crear, editar ni eliminar

#### Scenario: Publicar
- **WHEN** el Company Admin completa el formulario con una imagen y lo guarda
- **THEN** la noticia aparece primera en la lista, con su imagen

#### Scenario: Eliminar
- **WHEN** el Company Admin confirma la eliminación
- **THEN** la noticia desaparece de la lista; si ya la había eliminado otra persona, la pantalla lo explica en vez de fallar

#### Scenario: Imagen rechazada
- **WHEN** el Company Admin guarda una noticia con una imagen no admitida
- **THEN** la pantalla explica el rechazo y conserva el título y el texto escritos
