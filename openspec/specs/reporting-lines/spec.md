# reporting-lines Specification

## Purpose

Permite a HR definir quién reporta a quién, para saber el jefe directo de cada empleado y construir después el organigrama.

## Requirements

### Requirement: Asignar el jefe directo
La API SHALL permitir a HR indicar, al crear o editar un empleado, el correo laboral de su jefe directo, de la misma empresa. El jefe es opcional y cada empleado MUST tener como máximo uno. Enviarlo vacío SHALL dejar al empleado sin jefe.

#### Scenario: Asignar
- **WHEN** HR indica el correo laboral de otro empleado de la empresa, con cualquier combinación de mayúsculas
- **THEN** el empleado queda con ese jefe y la consulta muestra su nombre y su correo

#### Scenario: Correo desconocido
- **WHEN** el correo no es de ningún empleado de la empresa, o es de otra empresa
- **THEN** la API responde 400 indicando el campo, con el mismo mensaje en ambos casos, y no cambia nada

### Requirement: Líneas de reporte sin ciclos
La API MUST rechazar que un empleado sea su propio jefe o que su jefe dependa de él, directa o indirectamente, también cuando dos asignaciones ocurren a la vez.

#### Scenario: Autoasignación
- **WHEN** HR indica como jefe el correo del propio empleado
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Ciclo indirecto
- **WHEN** A es jefe de B, B es jefe de C y HR asigna a C como jefe de A
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Asignaciones cruzadas simultáneas
- **WHEN** a la vez se asigna a A como jefe de B y a B como jefe de A
- **THEN** solo una se guarda y la otra responde 409

### Requirement: Jefe en las pantallas
El alta y la edición SHALL ofrecer el correo laboral del jefe, mostrar el nombre del jefe actual y explicar cada rechazo conservando lo escrito, en español e inglés, cumpliendo `web-appearance` en 1920 y 390 píxeles.

#### Scenario: Ciclo en la pantalla
- **WHEN** HR guarda un jefe que formaría un ciclo
- **THEN** ve el motivo y el formulario conserva lo escrito

### Requirement: Solo los activos pueden ser jefes
La API MUST rechazar como jefe a quien está de baja, con la misma respuesta que un correo desconocido.

#### Scenario: Jefe de baja
- **WHEN** HR indica como jefe el correo de alguien de baja
- **THEN** la API responde 400 indicando el campo y no cambia nada
