# Tasks

Cada grupo va en su propia rama, con `/code-review` y `/security-review` antes de integrarlo a `main`.

## 1. T11: dominio, migración y auditoría

- [x] 1.1 `Company` valida la zona horaria y el idioma al crearse y editarse, suspende y reactiva, y no permite cambiar el identificador; pruebas de dominio
- [x] 1.2 Migración con `must_change_password`, `audit_entries` (política por empresa, solo inserción) y las funciones `list_companies`, `register_company` y `set_company_status`; pruebas de integración de permisos y aislamiento con PostgreSQL real

## 2. T12: revalidación y cambio de contraseña

- [x] 2.1 Middleware que rechaza con 401 la cuenta inexistente o de una empresa suspendida, y con 403 la que debe cambiar su contraseña; pruebas con un token vigente
- [x] 2.2 `POST /auth/change-password` y `MustChangePassword` en la respuesta de `/auth/me`; una contraseña actual incorrecta cuenta como intento fallido del bloqueo; pruebas de contraseña actual incorrecta, bloqueo, nueva inválida y cambio correcto

## 3. T13: empresas del Platform Admin

- [x] 3.1 Registro atómico de empresa y Company Admin inicial, con `POST /companies` y `GET /companies`; pruebas de duplicados, datos inválidos y reversión
- [x] 3.2 `POST /companies/{id}/suspend` y `/reactivate` con su registro de auditoría; pruebas de inicio de sesión y de sesión abierta tras suspender

## 4. T14: configuración y cierre

- [x] 4.1 `GET /company` y `PUT /company` para el Company Admin, con una fila de auditoría por campo cambiado; pruebas de otros roles y de valores inválidos
- [x] 4.2 README, `docs/design.md` y propósito de las especificaciones; archivar `manage-companies`
