# Spec Delta

## MODIFIED Requirements

### Requirement: Desactivar una cuenta
La API SHALL permitir al Company Admin desactivar una cuenta de su empresa. La desactivación MUST ser definitiva: no hay forma de reactivar. Una cuenta desactivada MUST NOT iniciar sesión, sus sesiones abiertas MUST rechazarse y su correo MUST seguir ocupado, salvo que se anonimice al empleado de la cuenta.

#### Scenario: Desactivación correcta
- **WHEN** el Company Admin desactiva una cuenta activa de su empresa
- **THEN** la cuenta queda desactivada y sus sesiones abiertas se rechazan en la siguiente petición

#### Scenario: Cuenta pendiente
- **WHEN** el Company Admin desactiva una cuenta pendiente
- **THEN** la cuenta queda desactivada y el enlace de su invitación deja de servir

#### Scenario: Ya desactivada
- **WHEN** se intenta desactivar una cuenta que ya está desactivada
- **THEN** la API lo rechaza como conflicto y no audita nada

#### Scenario: Correo ocupado
- **WHEN** se invita el correo de una cuenta desactivada
- **THEN** la API responde el mismo conflicto que para cualquier correo con cuenta

#### Scenario: Cuenta de otra empresa
- **WHEN** el identificador pertenece a una cuenta de otra empresa o no existe
- **THEN** la API responde que no existe, sin distinguir los dos casos

#### Scenario: Otro rol o sin sesión
- **WHEN** alguien que no es Company Admin, o sin sesión, intenta desactivar una cuenta
- **THEN** la API lo rechaza como no autorizado o no autenticado y la cuenta no cambia

#### Scenario: Auditoría
- **WHEN** se desactiva una cuenta
- **THEN** queda registrado quién lo hizo, cuándo y qué cuenta
