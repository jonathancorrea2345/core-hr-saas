# Tasks

## 1. API

- [ ] 1.1 Exportación: `GET /employees/{id}/data-export` (HR) y `GET /me/data-export` (Employee), con su contrato en `Contracts` y su entrada de auditoría; pruebas con PostgreSQL real del contenido completo, sin secretos de la cuenta, permisos y aislamiento entre empresas.
- [ ] 1.2 Anonimización: `Employee.Anonymize` en `Domain`, migración con `anonymized_at`, `POST /employees/{id}/anonymization`, foto y cuenta incluidas, rechazo del reingreso y del último Company Admin, auditoría; pruebas de dominio e integración, incluida la atomicidad y la concurrencia con un reingreso.

## 2. Web

- [ ] 2.1 «Descargar datos personales» en la ficha del empleado y «Descargar mis datos» en «Mi perfil», en español e inglés; revisión en Chrome con Compose a 1920 y 390 px.
- [ ] 2.2 «Anonimizar» en la ficha de quien se fue, pantalla de confirmación y ficha del anonimizado; revisión en Chrome con Compose a 1920 y 390 px.

## 3. Cierre

- [ ] 3.1 Recorrido E2E: descargar los datos, dar de baja y anonimizar; dos corridas contra Compose.
- [ ] 3.2 README y `docs/design.md`; `npx openspec validate --all --strict`.
