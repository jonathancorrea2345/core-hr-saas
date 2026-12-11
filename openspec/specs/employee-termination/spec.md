# employee-termination Specification

## Purpose

Permite a HR registrar que un empleado dejó la empresa, corregir una baja equivocada y reingresar a quien vuelve, sin borrar su registro.

## Requirements

### Requirement: Dar de baja
La API SHALL permitir a HR dar de baja a un empleado activo indicando la fecha, el motivo y la versión consultada. El motivo MUST ser uno de: renuncia, despido, fin de contrato, jubilación, fallecimiento u otro. El empleado queda de baja, sin cargo, departamento ni jefe, y su registro MUST NOT borrarse.

#### Scenario: Baja
- **WHEN** HR da de baja a un empleado sin reportes con la fecha de hoy y un motivo
- **THEN** queda de baja y su consulta muestra la fecha y el motivo

#### Scenario: Ya está de baja o cambió
- **WHEN** HR da de baja a quien ya lo está, o con una versión anterior
- **THEN** la API responde 409 y no cambia nada

### Requirement: Fecha de baja
La fecha de baja MUST NOT ser futura, anterior a la fecha de ingreso, anterior a la última entrada del historial ni anterior al último cambio de quienes reportan directamente al empleado.

#### Scenario: Fecha no admitida
- **WHEN** la fecha incumple alguna de esas condiciones
- **THEN** la API responde 400 indicando el campo y no cambia nada

#### Scenario: Todavía no ingresó
- **WHEN** HR intenta dar de baja a quien tiene una fecha de ingreso futura
- **THEN** la API rechaza cualquier fecha

### Requirement: Reasignar los reportes directos
Dar de baja a un empleado con reportes directos MUST exigir el correo laboral del nuevo jefe. Todos los reportes pasan a esa persona con la fecha de la baja. El nuevo jefe SHALL poder ser uno de ellos, y entonces hereda el jefe de quien se va. MUST NOT ser quien se va ni alguien que depende de un reporte.

#### Scenario: Un tercero
- **WHEN** HR indica como nuevo jefe a un empleado activo que no depende de quien se va
- **THEN** todos los reportes quedan con ese jefe y una entrada en su historial

#### Scenario: Uno de los reportes
- **WHEN** HR indica como nuevo jefe a uno de los reportes
- **THEN** ese queda con el jefe de quien se va, o sin jefe si no tenía, y los demás le reportan

#### Scenario: Sin nuevo jefe o no admitido
- **WHEN** falta el nuevo jefe, es quien se va, está de baja, es desconocido o depende de un reporte
- **THEN** la API rechaza la baja y no cambia nada

### Requirement: Reingresar
La API SHALL permitir a HR reingresar a un empleado de baja que no fue anonimizado, indicando la fecha, el cargo, el departamento, el jefe opcional y la versión consultada. La fecha MUST ser posterior o igual a la de la baja y no futura. El empleado vuelve a estar activo y conserva su fecha de ingreso original.

#### Scenario: Reingreso
- **WHEN** HR reingresa con una fecha posterior a la baja
- **THEN** el empleado queda activo y el historial conserva la baja y agrega el reingreso

#### Scenario: Fecha no admitida
- **WHEN** la fecha es anterior a la baja o futura
- **THEN** la API responde 400 indicando el campo y no cambia nada

#### Scenario: Empleado anonimizado
- **WHEN** HR reingresa a un empleado anonimizado, con cualquier fecha
- **THEN** la API responde 409 y no cambia nada

### Requirement: Anular una baja
Un reingreso con la misma fecha de la baja SHALL anularla: la baja desaparece del historial. Los reportes reasignados MUST NOT volver por sí solos.

#### Scenario: Persona equivocada
- **WHEN** HR reingresa, con la fecha de la baja, el mismo cargo, departamento y jefe
- **THEN** el empleado queda activo y su historial queda como antes de la baja

### Requirement: Baja y reingreso en las pantallas
La web SHALL ofrecer a HR, desde la ficha del empleado, la baja de quien está activo y el reingreso de quien está de baja, en español e inglés, cumpliendo `web-appearance` en 1920 y 390 píxeles. La baja MUST pedir una confirmación y un rechazo SHALL explicarse conservando lo escrito.

#### Scenario: Confirmar la baja
- **WHEN** HR pide dar de baja a un empleado
- **THEN** ve su nombre, completa fecha, motivo y, si tiene reportes, el nuevo jefe, y solo al confirmar se guarda
