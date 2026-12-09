# Spec Delta

## MODIFIED Requirements

### Requirement: Acceso solo para HR
Solo el rol HR SHALL administrar a los empleados, en la API y en la web: crear, editar completos, dar de baja, reingresar y ver el historial. El Manager y el Employee SHALL acceder solo a las vistas de `employee-access`, y los demás roles MUST NOT acceder a los empleados.

#### Scenario: Otros roles
- **WHEN** un Platform Admin o un Company Admin pide empleados
- **THEN** recibe 403, y sin sesión 401

#### Scenario: Administración de empleados
- **WHEN** un Manager o un Employee intenta crear, editar completo, dar de baja, reingresar o ver el historial de un empleado
- **THEN** recibe 403 y no cambia nada
