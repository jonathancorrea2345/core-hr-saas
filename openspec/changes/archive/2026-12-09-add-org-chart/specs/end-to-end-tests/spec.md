# Spec Delta

## ADDED Requirements

### Requirement: Recorrido del organigrama
La suite SHALL verificar que un Employee ve el organigrama de su empresa, expande un nodo y encuentra a una persona por su nombre, e incluir la pantalla en la comprobación de 390 píxeles.

#### Scenario: Ver y buscar
- **WHEN** HR da de alta a un jefe con un reporte y un Employee con cuenta abre el organigrama
- **THEN** expande al jefe, ve a su reporte con su cargo, y al buscar el nombre del reporte el camino queda abierto y la persona marcada
