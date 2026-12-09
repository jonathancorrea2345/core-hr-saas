# employment-history Specification

## Purpose

Conserva qué cargo, departamento y jefe tuvo cada empleado y desde qué fecha rigió cada situación.

## Requirements

### Requirement: Entradas del historial
Cada empleado SHALL tener una entrada inicial vigente desde su fecha de ingreso, y cada cambio de cargo, departamento o jefe SHALL agregar una entrada con la situación completa y su fecha de vigencia. Editar otros datos MUST NOT crear entradas.

#### Scenario: Alta
- **WHEN** HR crea un empleado
- **THEN** su historial tiene una entrada con su fecha de ingreso

#### Scenario: Ascenso
- **WHEN** HR cambia el cargo con una fecha de vigencia
- **THEN** el historial agrega una entrada con esa fecha y conserva la anterior

#### Scenario: Empleados anteriores
- **WHEN** se actualiza un sistema que ya tenía empleados
- **THEN** cada uno tiene una entrada con su fecha de ingreso y su situación actual

### Requirement: Fecha de vigencia
La fecha de vigencia SHALL ser, si no se indica, el día actual en la zona horaria de la empresa. MUST NOT ser futura, anterior a la fecha de ingreso ni anterior a la última entrada. Si la última entrada quedó después del día actual (la empresa movió su zona horaria hacia el oeste), SHALL admitirse la fecha de esa entrada.

#### Scenario: Fecha pasada válida
- **WHEN** HR indica una fecha posterior a la última entrada y anterior a hoy
- **THEN** la entrada queda con esa fecha

#### Scenario: Fecha no admitida
- **WHEN** la fecha es futura o anterior a la última entrada
- **THEN** la API responde 400 indicando el campo y no cambia nada

#### Scenario: Todavía no ingresó
- **WHEN** HR cambia el cargo de un empleado cuya fecha de ingreso es futura
- **THEN** se actualiza su entrada inicial, sin crear otra

### Requirement: Correcciones
Un cambio con la misma fecha de vigencia que la última entrada SHALL reemplazarla. Si al reemplazarla queda igual a la anterior, la entrada SHALL desaparecer. Corregir la fecha de ingreso SHALL mover la entrada inicial.

#### Scenario: Error corregido el mismo día
- **WHEN** HR guarda un cargo equivocado y luego el correcto con la misma fecha
- **THEN** el historial muestra solo el correcto en esa fecha

#### Scenario: Volver atrás
- **WHEN** HR repone, con la misma fecha, la situación de la entrada anterior
- **THEN** la última entrada desaparece

#### Scenario: Ingreso posterior al primer cambio
- **WHEN** HR mueve la fecha de ingreso más allá de la segunda entrada
- **THEN** la API responde 400 indicando el campo y no cambia nada

### Requirement: Nombres del momento
El historial SHALL conservar los nombres de cargo y departamento (con sus superiores) que regían al crear cada entrada. Renombrar o eliminar un cargo o departamento MUST NOT alterar el historial, y el historial MUST NOT impedir eliminarlos.

#### Scenario: Cargo eliminado
- **WHEN** nadie tiene hoy un cargo que aparece en un historial y HR lo elimina
- **THEN** se elimina y el historial sigue mostrando su nombre

### Requirement: Consultar el historial
Solo HR SHALL consultar el historial de un empleado de su empresa, en la API y en la ficha de la web, del cambio más reciente al más antiguo. Un empleado de otra empresa y uno que no existe MUST dar el mismo 404.

#### Scenario: En la ficha
- **WHEN** HR abre un empleado con dos cambios
- **THEN** ve tres entradas con su fecha, cargo, departamento y jefe

### Requirement: Bajas y reingresos en el historial
El historial SHALL mostrar cada baja con su fecha y motivo, y cada reingreso con su fecha y la situación con la que volvió. Las correcciones del mismo día MUST NOT cruzar una baja: un reingreso con la misma situación de antes se conserva.

#### Scenario: Se fue y volvió
- **WHEN** HR consulta a quien fue dado de baja y reingresó
- **THEN** ve, del más reciente al más antiguo, el reingreso, la baja y lo anterior

#### Scenario: Corregir el reingreso
- **WHEN** HR cambia el cargo con la fecha del reingreso y deja el que tenía antes de la baja
- **THEN** la entrada del reingreso se conserva con ese cargo

#### Scenario: Fecha de ingreso después de una baja
- **WHEN** HR mueve la fecha de ingreso más allá de la primera baja
- **THEN** la API responde 400 indicando el campo y no cambia nada
