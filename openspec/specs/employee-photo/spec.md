# employee-photo Specification

## Purpose

Permite que cada empleado ponga, cambie y quite su propia foto, la guarda en la base de datos con las mismas garantías de aislamiento que el resto de los datos de la empresa y la muestra a todas las cuentas de la empresa, validando por contenido que sea una imagen JPEG o PNG de hasta 500 KB. La foto es dato personal.

## Requirements

### Requirement: Foto del propio empleado
La API SHALL permitir que el empleado vinculado a la cuenta ponga, cambie y quite su foto (`PUT /me/photo` y `DELETE /me/photo`). La empresa y el empleado MUST salir de la cuenta autenticada, nunca de la petición, y nadie más (HR, otros roles, el Platform Admin, quien no inició sesión) MUST poder cambiar la foto de otra persona.

#### Scenario: Poner la foto
- **WHEN** un Employee vinculado sube un PNG de 100 KB
- **THEN** la API responde 204 y la foto queda guardada para su empleado

#### Scenario: Cambiar la foto
- **WHEN** quien ya tiene foto sube otra
- **THEN** la nueva reemplaza a la anterior y no queda más que una foto por empleado

#### Scenario: Quitar la foto
- **WHEN** quien tiene foto la quita
- **THEN** la API responde 204 y deja de tener foto; quitar una foto que no existe también responde 204

#### Scenario: Sin vínculo o sin permiso
- **WHEN** sube una foto una cuenta Employee sin empleado vinculado, el Platform Admin o alguien sin sesión
- **THEN** recibe 404, 403 y 401 respectivamente, y no se guarda nada

#### Scenario: El propio registro dice si hay foto
- **WHEN** el Employee pide su perfil (`GET /me`) sin foto, con foto y después de quitarla
- **THEN** el campo `hasPhoto` es falso, verdadero y falso, y ninguna otra ruta de empleados lo informa

#### Scenario: Empresa y empleado de la cuenta
- **WHEN** un Employee sube una foto
- **THEN** se guarda para su propio empleado y empresa, sin importar lo que traiga la petición

### Requirement: Validación de la foto
La API SHALL aceptar solo JPEG o PNG de hasta 500 KB, verificados por el contenido del archivo y no por su nombre ni por el tipo declarado. Todo lo demás MUST rechazarse sin guardar nada: 400 si no es JPEG ni PNG o está vacío, y 413 si pasa de 500 KB.

#### Scenario: Tipo no admitido
- **WHEN** sube un SVG, un GIF o un archivo de texto con nombre `foto.png`
- **THEN** recibe 400 y no se guarda nada

#### Scenario: Demasiado grande
- **WHEN** sube un JPEG de más de 500 KB
- **THEN** recibe 413 y no se guarda nada

### Requirement: Ver la foto de un empleado
La API SHALL entregar la foto de un empleado activo a cualquier cuenta de Company Admin, HR, Manager o Employee de su misma empresa (`GET /employees/{id}/photo`), con el tipo de contenido guardado, `X-Content-Type-Options: nosniff` y un `ETag`. MUST responder 404 cuando el empleado no tiene foto, no existe, se fue de la empresa o es de otra empresa, sin distinguir entre estos casos; y el Platform Admin y quien no inició sesión MUST NOT recibirla.

#### Scenario: Una foto de la empresa
- **WHEN** una cuenta de la empresa pide la foto de un compañero que la tiene
- **THEN** recibe 200 con la imagen, su tipo y `nosniff`

#### Scenario: Sin foto
- **WHEN** pide la foto de alguien que no la subió
- **THEN** recibe 404

#### Scenario: Otra empresa
- **WHEN** una cuenta pide la foto de un empleado de otra empresa
- **THEN** recibe 404, igual que si no existiera

#### Scenario: Quien se fue
- **WHEN** pide la foto de alguien que se fue de la empresa
- **THEN** recibe 404

#### Scenario: Sin permiso
- **WHEN** el Platform Admin o alguien sin sesión pide una foto
- **THEN** recibe 403 y 401, respectivamente

### Requirement: Almacenamiento aislado de la foto
La foto SHALL guardarse en la base de datos en una tabla propia, separada de `employees`, con `tenant_id`, filtro de consulta de EF Core y política de Row-Level Security, y con un máximo de una foto por empleado. El rol de la aplicación MUST tener solo los permisos de datos que necesita sobre esa tabla, y ninguna consulta de listas de empleados SHALL leer el contenido de la foto.

#### Scenario: Aislamiento entre empresas
- **WHEN** hay fotos de dos empresas y una cuenta de una de ellas consulta
- **THEN** la base solo le deja ver las de su empresa

#### Scenario: Una foto por empleado
- **WHEN** se intenta guardar una segunda fila para el mismo empleado
- **THEN** la base la rechaza

### Requirement: Foto en «Mi perfil»
La web SHALL mostrar en «Mi perfil» la foto actual, o las iniciales si no hay, y SHALL permitir subir una foto nueva y quitarla, con protección contra falsificación de peticiones, en español e inglés. Los rechazos de la API (tipo no admitido, tamaño excedido) MUST mostrarse como un mensaje claro y la pantalla MUST usarse en pantalla estrecha sin desplazamiento lateral de la página.

#### Scenario: Subir desde el perfil
- **WHEN** un Employee elige un JPEG válido en «Mi perfil» y lo envía
- **THEN** la pantalla muestra su foto nueva y avisa que se guardó

#### Scenario: Archivo rechazado
- **WHEN** elige un archivo que no es JPEG ni PNG, o que pasa de 500 KB
- **THEN** la pantalla lo dice y conserva la foto anterior

#### Scenario: Quitar
- **WHEN** quita su foto
- **THEN** la pantalla vuelve a mostrar sus iniciales

### Requirement: Imagen servida por la web
La web SHALL servir las fotos a las cuentas de la empresa a través de su propia ruta, pidiéndolas a la API con la cuenta del usuario, con `Cache-Control: private`, `ETag` y el mismo `nosniff`, de modo que el navegador no las vuelva a descargar mientras no cambien. Las imágenes SHALL pedirse de forma perezosa, sin descargar a la vez las de todos los empleados.

#### Scenario: Caché
- **WHEN** el navegador vuelve a pedir una foto que no cambió
- **THEN** la web responde 304 sin volver a enviar la imagen
