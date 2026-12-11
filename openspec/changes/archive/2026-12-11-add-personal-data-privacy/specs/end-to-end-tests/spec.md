# Spec Delta

## ADDED Requirements

### Requirement: Recorrido de privacidad
La suite SHALL verificar que HR descarga los datos de un empleado, lo da de baja y lo anonimiza, e incluir la confirmación en la comprobación de 390 píxeles.

#### Scenario: Exportar y anonimizar
- **WHEN** HR descarga los datos de un empleado que creó, lo da de baja y confirma la anonimización
- **THEN** el archivo contenía su nombre, y la ficha ya no lo muestra ni ofrece reingresarlo
