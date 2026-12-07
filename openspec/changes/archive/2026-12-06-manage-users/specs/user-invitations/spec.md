# Spec Delta

## MODIFIED Requirements

### Requirement: Lista de cuentas de la empresa
La API SHALL listar al Company Admin las cuentas de su empresa con su correo, rol y estado, que es pendiente mientras la cuenta no tiene contraseña, activa después y desactivada cuando el Company Admin la desactivó, sea cual fuere el estado anterior. La lista MUST mostrar solo las cuentas de la empresa del usuario autenticado.

#### Scenario: Cuentas de la empresa
- **WHEN** el Company Admin pide la lista
- **THEN** ve las cuentas de su empresa, cada una con su correo, rol y estado

#### Scenario: Cuenta desactivada
- **WHEN** una cuenta de la empresa está desactivada
- **THEN** la lista la muestra con el estado desactivada

#### Scenario: Otra empresa
- **WHEN** existen cuentas de otras empresas
- **THEN** ninguna aparece en la lista

#### Scenario: Otro rol
- **WHEN** una persona que no es Company Admin pide la lista
- **THEN** la API la rechaza como no autorizada

## ADDED Requirements

### Requirement: Cuenta desactivada
Una cuenta desactivada MUST NOT aceptar una invitación ni recibir una invitación reenviada.

#### Scenario: Aceptar con una cuenta desactivada
- **WHEN** se usa el enlace de una invitación de una cuenta que fue desactivada
- **THEN** la API lo rechaza como enlace no válido o vencido y la contraseña no se define

#### Scenario: Reenviar a una cuenta desactivada
- **WHEN** se intenta reenviar la invitación de una cuenta desactivada
- **THEN** la API lo rechaza como conflicto y no envía nada
