# Spec Delta

## ADDED Requirements

### Requirement: Recorrido de activos
La suite SHALL verificar que HR crea un activo y se lo asigna a un empleado, que ese Employee lo ve en «Mis activos» sin poder modificarlo, que HR lo devuelve y lo retira, e incluir las pantallas de activos en la comprobación de 390 píxeles.

#### Scenario: Crear, asignar, ver, devolver y retirar
- **WHEN** HR crea un activo, lo asigna a un empleado, el Employee abre «Mis activos», y después HR registra la devolución y retira el activo
- **THEN** el Employee ve el activo sin opciones de modificar, la ficha pasa el activo a devuelto y el inventario lo muestra retirado
