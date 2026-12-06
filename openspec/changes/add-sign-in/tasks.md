# Tasks

Cada grupo va en su propia rama, con `/code-review` y `/security-review` antes de integrarlo a `main`.

## 1. T7: aislamiento de empresas

- [x] 1.1 Migración con Row-Level Security y filtro de consulta en `companies`, con pruebas de aislamiento
- [x] 1.2 Resolver que un contexto con la conexión ya abierta conserve la empresa anterior

## 2. T8: cuentas y autenticación en la API

- [ ] 2.1 Cuentas con Identity: migración, permisos de `corehr_app`, Row-Level Security y filtro de consulta
- [ ] 2.2 Función de búsqueda de la empresa por correo, con pruebas de permisos
- [ ] 2.3 Inicio de sesión con bloqueo temporal y rechazo de empresas suspendidas
- [ ] 2.4 Empresa tomada del token y endpoint de la cuenta autenticada

## 3. T9: datos demo

- [ ] 3.1 Carga repetible y habilitada por configuración del Platform Admin y las dos empresas
- [ ] 3.2 Contraseñas demo en `appsettings.Development.json`; fuera de `Development`, variables de entorno y rechazo de las públicas, con pruebas

## 4. T10: inicio de sesión en la web

- [ ] 4.1 Páginas de inicio y cierre de sesión, y página de la cuenta, en español e inglés y adaptables
- [ ] 4.2 Claves de DataProtection persistentes en la API y la web
- [ ] 4.3 README y `docs/design.md`; actualizar el propósito de la especificación de aislamiento
