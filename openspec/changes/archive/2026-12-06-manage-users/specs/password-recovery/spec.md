# Spec Delta

## ADDED Requirements

### Requirement: Cuenta desactivada
Una cuenta desactivada MUST NOT recibir el enlace de recuperación ni poder restablecer su contraseña, y la respuesta MUST ser la misma que para una cuenta que no existe.

#### Scenario: Solicitud de una cuenta desactivada
- **WHEN** se pide la recuperación del correo de una cuenta desactivada
- **THEN** la API responde lo mismo que para cualquier cuenta y no envía ningún correo

#### Scenario: Enlace anterior a la desactivación
- **WHEN** se usa un enlace de recuperación enviado antes de desactivar la cuenta
- **THEN** la API lo rechaza como enlace no válido o vencido y la contraseña no cambia
