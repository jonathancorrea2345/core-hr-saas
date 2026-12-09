# Spec Delta

## ADDED Requirements

### Requirement: Estado del empleado
Cada empleado SHALL estar activo o de baja. Quien está de baja MUST NOT poder editarse hasta reingresar, y su documento y su correo laboral SHALL seguir ocupados.

#### Scenario: Editar a quien está de baja
- **WHEN** HR edita un empleado de baja
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Documento de quien está de baja
- **WHEN** HR crea un empleado con el documento o el correo laboral de alguien de baja
- **THEN** la API responde 409

## MODIFIED Requirements

### Requirement: Buscar empleados
La API SHALL listar los empleados de la empresa por páginas de 20, ordenados por apellido y nombre, con filtros combinables por nombre (sin distinguir mayúsculas ni tildes), departamento, cargo y estado, e indicar el total. Sin filtro de estado SHALL listar solo los activos. MUST responder en menos de 2 segundos con 5.000 empleados.

#### Scenario: Filtros combinados
- **WHEN** HR filtra por parte del nombre y por departamento
- **THEN** solo recibe los empleados que cumplen ambos

#### Scenario: Página siguiente
- **WHEN** hay más de 20 resultados y HR pide la segunda página
- **THEN** recibe los siguientes y el mismo total

#### Scenario: Por estado
- **WHEN** HR filtra por quienes están de baja
- **THEN** solo recibe esos, sin cargo ni departamento
