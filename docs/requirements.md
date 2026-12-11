# Core HR SaaS: Requerimientos (v1)

Estado: **Aprobado** (2026-12-05)

## 1. Visión y alcance

Un SaaS multiempresa en el que compañías de cualquier país administran sus empleados y su estructura organizacional. La primera versión es un MVP.

**Dentro del alcance:** registro y configuración de empresas, usuarios y roles, empleados, estructura organizacional, organigrama y noticias de la empresa.

**Fuera del alcance de la v1:** ausencias, nómina, facturación y planes de suscripción, reclutamiento, evaluaciones de desempeño, roles definidos por la empresa, reglas por país y campos personalizados. También el control de asistencia.

**Restricciones:** .NET (proyecto web y API), PostgreSQL, Clean Architecture y desarrollo guiado por especificaciones.

## 2. Roles

Los roles son fijos.

| Rol | Responsabilidad |
|---|---|
| Platform Admin | Administra las empresas. No tiene acceso a datos de empleados. |
| Company Admin | Configura la empresa; administra usuarios y roles; publica las noticias de la empresa. |
| HR | Administra empleados y estructura organizacional. |
| Manager | Consulta los datos laborales de su equipo. |
| Employee | Consulta su perfil, el organigrama y las noticias; edita sus datos de contacto. |

Todas las cuentas de una empresa (Company Admin, HR, Manager y Employee) leen sus noticias; solo el Company Admin las escribe.

## 3. Requerimientos funcionales

### Empresas

**FR-01 Registrar una empresa** (Platform Admin)
- El registro es manual; no hay autoservicio.
- Una empresa nueva tiene nombre, zona horaria, idioma por defecto y un Company Admin inicial.
- Se rechaza un identificador de empresa duplicado.

**FR-02 Suspender o reactivar una empresa** (Platform Admin)
- Los usuarios de una empresa suspendida no pueden iniciar sesión. Sus datos se conservan.

**FR-03 Configurar la empresa** (Company Admin)
- Se pueden editar nombre, zona horaria, idioma por defecto y tipos de documento de identidad.

### Usuarios y acceso

**FR-04 Invitar usuarios** (Company Admin)
- Una cuenta de usuario pertenece a una sola empresa.
- La persona invitada recibe un enlace de un solo uso, con vencimiento, para definir su contraseña.

**FR-05 Autenticarse**
- Los usuarios pueden iniciar sesión, cerrarla y recuperar su contraseña.
- Un inicio de sesión fallido no revela si la cuenta existe.

**FR-06 Administrar roles y acceso** (Company Admin)
- Se pueden asignar roles y desactivar usuarios.
- Una empresa siempre conserva al menos un Company Admin activo.

### Empleados

**FR-07 Crear un empleado** (HR)
- Obligatorios: nombre, apellido, tipo y número de documento, correo laboral, fecha de ingreso, cargo y departamento.
- El documento (tipo y número) y el correo laboral son únicos dentro de la empresa.
- Un empleado puede existir sin cuenta de usuario.

**FR-08 Editar un empleado** (HR; Employee solo sus datos de contacto)
- Los cambios de cargo, departamento o jefe se guardan en el historial con su fecha de vigencia.

**FR-09 Dar de baja y recontratar** (HR)
- La baja registra fecha y motivo; el registro nunca se borra físicamente.
- Dar de baja a un empleado con reportes directos exige reasignarlos.

**FR-10 Buscar empleados**
- Filtros por nombre, departamento, cargo y estado, con paginación.
- Cada rol ve solo los datos que tiene permitidos.

**FR-15 Importar empleados desde CSV** (HR)
- Una plantilla descargable define las columnas; se aplican las mismas validaciones de FR-07 y FR-13.
- Los departamentos y cargos deben existir. Los jefes se referencian por correo laboral y pueden venir en el mismo archivo.
- Los errores se informan por fila. Si alguna fila falla, no se importa nada.

### Estructura organizacional

**FR-11 Administrar departamentos** (HR)
- Los departamentos forman una jerarquía sin ciclos.
- No se puede eliminar un departamento con empleados activos o subdepartamentos.

**FR-12 Administrar cargos** (HR)
- No se puede eliminar un cargo en uso.

**FR-13 Asignar jefes** (HR)
- Cada empleado tiene como máximo un jefe directo.
- Se rechazan la autoasignación y las líneas de reporte circulares.

### Organigrama

**FR-14 Ver el organigrama** (todos los roles de la empresa)
- Se construye con las líneas de reporte y muestra nombre y cargo de los empleados activos.
- Los nodos se pueden expandir y contraer, y se puede buscar una persona.

### Noticias

**FR-16 Publicar y editar noticias** (Company Admin)
- Una noticia tiene un título (hasta 120 caracteres), un texto (hasta 5.000) y, opcionalmente, una imagen.
- Se publica al guardarse: no hay borradores ni fecha de publicación. Editar exige la versión consultada, como los demás formularios.
- El texto es texto plano: no se interpreta HTML, y las direcciones `http://` y `https://` se muestran como enlaces.
- La imagen es una sola, JPEG o PNG de hasta 1 MB, verificada por su contenido.

**FR-17 Eliminar una noticia** (Company Admin)
- La eliminación es definitiva y borra también la imagen, previa confirmación.

**FR-18 Leer las noticias** (todos los roles de la empresa)
- La lista muestra la más nueva primero, en páginas de 20, con el comienzo del texto; cada noticia se abre con su texto completo.
- HR, Manager y Employee no ven opciones para crear, editar ni eliminar. El Platform Admin no accede.

## 4. Requerimientos no funcionales

- **NFR-01 Aislamiento entre empresas:** ninguna petición puede leer ni modificar datos de otra empresa. Cubierto por pruebas automáticas.
- **NFR-02 Seguridad:** solo HTTPS, contraseñas con hash y autorización aplicada por la API.
- **NFR-03 Auditoría:** los cambios en empleados, roles, configuración de la empresa y noticias registran quién, cuándo y qué; el registro de una noticia no guarda su contenido.
- **NFR-04 Privacidad:** GDPR como referencia: acceso, exportación y anonimización de datos personales. El cumplimiento legal por mercado se revisa por separado.
- **NFR-05 Localización:** interfaz y correos del sistema en español e inglés.
- **NFR-06 Tiempo:** las marcas de tiempo se guardan en UTC y se muestran en la zona horaria de la empresa; las fechas de calendario (como la de ingreso) no tienen zona horaria.
- **NFR-07 Rendimiento:** las listas y el organigrama responden en menos de 2 segundos con 5.000 empleados por empresa.
- **NFR-08 Adaptabilidad:** la web se puede usar en escritorio, tableta y teléfono.
