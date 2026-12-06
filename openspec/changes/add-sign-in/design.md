# Design

## Context

La empresa se fija al abrir la conexión (`app.tenant_id`) y hoy ninguna petición tiene empresa. Solo `departments` tiene Row-Level Security. Para iniciar sesión hay que encontrar la cuenta antes de saber su empresa.

## Goals / Non-Goals

**Goals:** iniciar y cerrar sesión; que la empresa salga de la cuenta; datos demo repetibles.

**Non-Goals:** lo listado para 2B en la propuesta; SSO; segundo factor.

## Decisions

- **ASP.NET Core Identity en la API, solo en Infrastructure**, con tokens de portador de Identity. Se descartan JWT propios: agregan claves y código sin necesidad.
- **Un rol por cuenta, en una columna.** Los roles son fijos, así que no hacen falta las tablas de roles de Identity.
- **El correo es único en todo el sistema**, porque se inicia sesión solo con correo y cada cuenta pertenece a una empresa. Es una excepción a "las restricciones de unicidad incluyen `tenant_id`".
- **Cuentas con Row-Level Security.** El Platform Admin no tiene `tenant_id`; sus filas solo se ven sin empresa establecida.
- **Búsqueda previa al inicio de sesión:** una función `SECURITY DEFINER`, propiedad de `corehr_migrator`, que recibe un correo normalizado y devuelve solo la empresa de la cuenta. Después se fija la empresa y se usa Identity bajo Row-Level Security. Se descarta dejar las cuentas sin política.
- **`companies`:** cada empresa solo ve y modifica su propia fila. El acceso del Platform Admin a todas las empresas se diseña en 2B.
- **La empresa se toma de un claim del token**, mediante la implementación de `ITenantContext` de la API.
- **Web:** la página de inicio de sesión se renderiza de forma estática; el token de la API se guarda en la cookie cifrada de la web y no se expone a scripts.
- **Claves de DataProtection** de la API y la web en volúmenes persistentes, para que las sesiones sobrevivan a un reinicio.
- **Datos demo** al arrancar la API, deshabilitados por defecto, con identificadores fijos para fijar la empresa antes de leer o escribir. Las migraciones no cargan datos.
- **Contraseñas demo:** en `appsettings.Development.json` (una para las cuentas de las empresas y otra para el Platform Admin, ficticias y públicas); fuera de `Development`, solo variables de entorno. Se descarta usar `.env` también en desarrollo: obliga a un paso manual sin ganar seguridad, porque los datos son ficticios.

## Risks / Trade-offs

- La función de búsqueda salta Row-Level Security → devuelve un solo dato, fija `search_path` y solo `corehr_app` puede ejecutarla.
- Si se despliega con `ASPNETCORE_ENVIRONMENT=Development`, las contraseñas públicas quedarían activas, y el rechazo no lo detecta porque la API cree estar en desarrollo → ASP.NET usa `Production` cuando la variable no está definida, solo `compose.yaml` fija `Development`, y la guía de despliegue deberá exigir otro valor. Fuera de `Development` la API se niega a arrancar con las contraseñas públicas, con prueba automática.
- Un token emitido sigue valiendo hasta vencer (1 hora), aunque después se bloquee la cuenta o se suspenda la empresa → 2B, junto con suspender empresas, revalida la empresa y la cuenta en cada petición.
- El bloqueo por intentos fallidos permite bloquear una cuenta ajena → el bloqueo es temporal.
- Las claves de DataProtection quedan sin cifrar en el volumen → aceptable en local; se revisa antes de desplegar.
