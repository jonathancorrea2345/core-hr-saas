# org-chart Specification

## Purpose

Permite a cualquier cuenta de la empresa ver quién trabaja en ella y bajo quién, con nombre y cargo, y buscar a una persona, sin exponer datos personales ni de contacto.

## Requirements

### Requirement: Organigrama en la API
La API SHALL entregar a cualquier cuenta de Company Admin, HR, Manager o Employee, tenga o no empleado vinculado, los empleados activos de su empresa: identificador, jefe directo, nombre, apellido, cargo e indicador de si tiene foto. No SHALL entregar la foto misma, correo, documento, contacto ni fechas; quien se fue MUST NOT aparecer, y el Platform Admin y quien no inició sesión MUST NOT recibirlo.

#### Scenario: Lista de activos
- **WHEN** una cuenta de la empresa pide el organigrama de una empresa con tres empleados activos y uno que se fue
- **THEN** recibe a los tres activos con su jefe, nombre y cargo, y no a quien se fue

#### Scenario: Solo nombre y cargo
- **WHEN** una cuenta pide el organigrama
- **THEN** cada nodo trae identificador, jefe, nombre, apellido, cargo e indicador de foto, y ningún dato de contacto, documento ni fecha, ni el contenido de ninguna foto

#### Scenario: Indicador de foto
- **WHEN** un empleado tiene foto y otro no
- **THEN** el primero llega con el indicador activo y el segundo con el indicador apagado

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
- **WHEN** la empresa tiene 5.000 empleados activos, parte de ellos con foto
- **THEN** la API responde en menos de 2 segundos

### Requirement: Pantalla del organigrama
La web SHALL ofrecer a los cuatro roles de empresa la pantalla «Organigrama», dibujada con una tarjeta por persona (foto, nombre y cargo) unida por líneas a su jefe, la raíz arriba y los reportes debajo. Quien no tiene foto SHALL mostrar un círculo con sus iniciales. Los nodos con reportes SHALL expandirse y contraerse, y quien tiene un jefe ausente MUST mostrarse como raíz. El dibujo MUST desplazarse de lado dentro de su cuadro, nunca la página, a 390 y a 1920 px.

#### Scenario: Árbol con nodos que se abren
- **WHEN** un Employee abre el organigrama de una empresa con tres niveles
- **THEN** ve las tarjetas de las raíces y, al expandir cada una, las de sus reportes, unidas por líneas

#### Scenario: Con foto y sin foto
- **WHEN** un empleado tiene foto y su compañero no
- **THEN** la tarjeta del primero muestra su foto y la del segundo, un círculo con sus iniciales

#### Scenario: Pantalla estrecha
- **WHEN** abre el organigrama a 390 px con un nivel de muchos hermanos
- **THEN** el dibujo se desplaza de lado dentro de su cuadro y la página no se desplaza

#### Scenario: Menú
- **WHEN** inician sesión un Company Admin, un HR, un Manager y un Employee
- **THEN** los cuatro ven «Organigrama» en el menú, y el Platform Admin no

### Requirement: Búsqueda en el organigrama
La pantalla SHALL permitir buscar a una persona por nombre, sin distinguir mayúsculas ni acentos, abriendo el camino hasta cada coincidencia y marcándola, y ocultando las ramas que no contienen ninguna coincidencia. MUST decirlo cuando nadie coincide, sin dibujar nada.

#### Scenario: Buscar a una persona
- **WHEN** busca un nombre que está en el tercer nivel
- **THEN** el camino hasta esa persona queda abierto y la persona, marcada, y las ramas sin coincidencia no aparecen

#### Scenario: Sin coincidencias
- **WHEN** busca un nombre que nadie tiene
- **THEN** la pantalla lo dice y no dibuja ninguna tarjeta
