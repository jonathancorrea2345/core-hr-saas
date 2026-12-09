# org-chart Specification

## Purpose

Permite a cualquier cuenta de la empresa ver quién trabaja en ella y bajo quién, con nombre y cargo, y buscar a una persona, sin exponer datos personales ni de contacto.

## Requirements

### Requirement: Organigrama en la API
La API SHALL entregar el organigrama de la empresa a cualquier cuenta de Company Admin, HR, Manager o Employee, tenga o no un empleado vinculado: todos los empleados activos de su empresa, cada uno con su identificador, el de su jefe directo, nombre, apellido y cargo. No SHALL entregar correo, documento, teléfono, correo personal, dirección ni fechas. Quien se fue de la empresa MUST NOT aparecer, y el Platform Admin y quien no inició sesión MUST NOT recibirlo.

#### Scenario: Lista de activos
- **WHEN** una cuenta de la empresa pide el organigrama de una empresa con tres empleados activos y uno que se fue
- **THEN** recibe a los tres activos con su jefe, nombre y cargo, y no a quien se fue

#### Scenario: Solo nombre y cargo
- **WHEN** una cuenta pide el organigrama
- **THEN** cada nodo trae identificador, jefe, nombre, apellido y cargo, y ningún dato de contacto, documento ni fecha

#### Scenario: Cualquier cuenta de la empresa
- **WHEN** piden el organigrama un Company Admin, un HR, un Manager y un Employee, este último sin empleado vinculado
- **THEN** los cuatro lo reciben

#### Scenario: Otra empresa
- **WHEN** una cuenta pide el organigrama
- **THEN** no recibe empleados de ninguna otra empresa

#### Scenario: Sin permiso
- **WHEN** el Platform Admin o alguien sin sesión pide el organigrama
- **THEN** recibe 403 y 401, respectivamente

#### Scenario: Rendimiento
- **WHEN** la empresa tiene 5.000 empleados activos
- **THEN** la API responde en menos de 2 segundos

### Requirement: Pantalla del organigrama
La web SHALL ofrecer a los cuatro roles de empresa la pantalla «Organigrama», con el árbol de la empresa armado con las líneas de reporte y mostrando nombre y cargo. Los nodos con reportes SHALL poder expandirse y contraerse. Un empleado cuyo jefe no aparece MUST mostrarse como raíz, y la pantalla MUST usarse en pantalla estrecha sin desplazamiento lateral de la página.

#### Scenario: Árbol con nodos que se abren
- **WHEN** un Employee abre el organigrama de una empresa con tres niveles
- **THEN** ve las raíces y, al expandir cada una, sus reportes con nombre y cargo

#### Scenario: Menú
- **WHEN** inician sesión un Company Admin, un HR, un Manager y un Employee
- **THEN** los cuatro ven «Organigrama» en el menú, y el Platform Admin no

### Requirement: Búsqueda en el organigrama
La pantalla SHALL permitir buscar a una persona por nombre, sin distinguir mayúsculas ni acentos, abriendo el camino hasta cada coincidencia y marcándola, y MUST decirlo cuando nadie coincide.

#### Scenario: Buscar a una persona
- **WHEN** busca un nombre que está en el tercer nivel
- **THEN** el camino hasta esa persona queda abierto y la persona, marcada

#### Scenario: Sin coincidencias
- **WHEN** busca un nombre que nadie tiene
- **THEN** la pantalla lo dice
