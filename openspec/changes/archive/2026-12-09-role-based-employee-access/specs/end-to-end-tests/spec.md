# Spec Delta

## ADDED Requirements

### Requirement: Recorrido del Manager y del Employee
La suite SHALL verificar que un Manager ve a su equipo sin datos personales y que un Employee ve su perfil y edita su contacto, e incluir esas pantallas en la comprobación de 390 píxeles.

#### Scenario: Equipo y perfil
- **WHEN** HR da de alta a un Manager con un reporte, ambos con cuenta, y cada uno inicia sesión
- **THEN** el Manager ve a su reporte sin su teléfono y el Employee edita el suyo y lo ve guardado
