# Tasks

Cada grupo va en su propia rama, con `/code-review` antes de integrarlo a `main` (y `/security-review` cuando el grupo toque autenticación o la sesión).

## 1. T15: cliente de la API, sesión y cambio de contraseña

- [x] 1.1 `ApiCompaniesClient` con un manejador que envía el token de la sesión y resultados con estado (correcto, rechazado con motivo, sesión rechazada, contraseña inicial pendiente, no disponible); `GET /session-ended` que cierra la cookie y lleva a `/login` con un aviso; pruebas con una API simulada
- [x] 1.2 Notificación `MustChangePassword` en la cookie al iniciar sesión, middleware que lleva a `/change-password` y pantalla de cambio de contraseña que reemite la cookie sin esa notificación; pruebas de contraseña actual incorrecta, nueva inválida, cambio correcto y acceso a otra página antes y después
- [x] 1.3 Políticas `PlatformAdmin` y `CompanyAdmin` en la web y menú por rol, con los textos en español e inglés; pruebas de otros roles y de sin sesión

## 2. T16: empresas del Platform Admin

- [x] 2.1 Página `/companies` con la lista y los botones de suspender y reactivar; pruebas de lista, suspensión, reactivación, sesión rechazada y API no disponible
- [x] 2.2 Página `/companies/new` con el formulario de registro y lista de zonas horarias; pruebas de registro correcto y de identificador repetido, correo repetido y datos inválidos conservando lo escrito salvo la contraseña

## 3. T17: configuración y cierre

- [ ] 3.1 Página `/company` con el identificador de solo lectura y el formulario de nombre, zona horaria e idioma; pruebas de ver, guardar, valores inválidos y otros roles
- [ ] 3.2 Recorrido completo contra la API real con Docker Compose, README, `docs/design.md` y propósito de la especificación; archivar `manage-companies-screens`
