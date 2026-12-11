# Tasks

## 1. API

- [x] 1.1 Exportación: `GET /employees/{id}/data-export` (HR) y `GET /me/data-export` (cualquier cuenta con empleado vinculado), con su contrato en `Contracts` (las cuentas como lista) y su entrada de auditoría; `CurrentAccountResponse` indica si la cuenta tiene un empleado vinculado; pruebas con PostgreSQL real del contenido completo, sin secretos de la cuenta, permisos y aislamiento entre empresas.
- [x] 1.2 Anonimización: `Employee.Anonymize` en `Domain`, migración con `anonymized_at`, `POST /employees/{id}/anonymization`, foto y cuentas incluidas (ninguna, una, dos, ya desactivada, y sin tocar las de otro empleado), rechazo del reingreso y de quien tiene una cuenta activa de HR o Company Admin, bloqueos en la subida de foto y en la invitación en el orden del diseño, auditoría de la anonimización y de cada cuenta desactivada; pruebas de dominio e integración, incluida la atomicidad y la concurrencia con un reingreso, una foto y una invitación.

## 2. Web

- [x] 2.1 «Descargar datos personales» en la ficha del empleado y «Descargar mis datos» en el menú de toda cuenta con empleado vinculado, en español e inglés; revisión en Chrome con Compose a 1920 y 390 px. Revisadas: menú, ficha de un empleado activo y de uno dado de baja, y aviso de descarga fallida en la cuenta.
- [x] 2.2 «Anonimizar» en la ficha de quien se fue, pantalla de confirmación y ficha del anonimizado; revisión en Chrome con Compose a 1920 y 390 px. Revisadas: ficha de quien se fue, confirmación, ficha del anonimizado y reingreso de un anonimizado.

## 3. Cierre

- [ ] 3.1 Recorrido E2E: descargar los datos, dar de baja y anonimizar; dos corridas contra Compose.
- [ ] 3.2 README y `docs/design.md`; `npx openspec validate --all --strict`.
