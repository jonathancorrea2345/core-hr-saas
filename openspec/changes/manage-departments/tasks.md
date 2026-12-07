# Tasks

Cada grupo va en su propia rama, con `/code-review` antes de integrarlo a `main`. `/security-review` se ejecuta también en el grupo 1, porque añade una política de autorización nueva y toca el aislamiento entre empresas.

## 1. T25: departamentos en la API

- [x] 1.1 `Domain`: `Department.Rename` y `Department.MoveTo`, la validación del nombre (obligatorio, sin espacios en los extremos, hasta 100 caracteres) y `DepartmentHierarchy.WouldCreateCycle`; pruebas unitarias del ciclo (a sí mismo, a un descendiente, a un hermano, a la raíz) y del nombre.
- [x] 1.2 Migración con el índice único `ix_departments_sibling_name` sobre `(tenant_id, COALESCE(parent_id, uuid cero), lower(name))`; pruebas directas en la base: hermano repetido con otras mayúsculas, raíz repetida, mismo nombre bajo otro padre.
- [ ] 1.3 Política `Hr`, servicio `DepartmentAdministration` y endpoints `POST|GET /departments`, `PUT|DELETE /departments/{id}` con el bloqueo de la empresa al mover y eliminar, y los títulos de conflicto en `Contracts`; pruebas de crear, nombre único (incluidas dos creaciones simultáneas), mover (ciclo y movimientos simultáneos), eliminar (hoja y con hijos), departamento ajeno e inexistente con el mismo 404, otros roles y sin sesión.

## 2. T26: pantallas y cierre

- [ ] 2.1 Política `Hr` en la web, menú «Departamentos» solo para HR, página `/departments` con el árbol y los formularios de crear, renombrar y mover, confirmación de eliminar, y textos en español e inglés; pruebas de cada rechazo, API caída, otros roles y textos en español.
- [ ] 2.2 Recorrido completo contra la API real con Docker Compose (crear un árbol, mover, intentar un ciclo, repetir un nombre, eliminar con hijos y sin ellos, y comprobar que otros roles reciben 403), README, `docs/design.md` con los riesgos aceptados, sincronizar las especificaciones y archivar el cambio.
