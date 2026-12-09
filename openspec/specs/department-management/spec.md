# department-management Specification

## Purpose

Permite a HR mantener la estructura de departamentos de su empresa: crearlos, listarlos, renombrarlos, moverlos en la jerarquía y eliminarlos, sin ciclos ni nombres repetidos entre hermanos. Incluye la pantalla de departamentos.

## Requirements

### Requirement: Crear y listar departamentos
La API SHALL permitir a HR crear un departamento de su empresa con un nombre y, opcionalmente, un departamento padre, y listar los departamentos de su empresa. La empresa MUST salir del usuario autenticado y nunca de la petición. El nombre SHALL ser obligatorio, sin espacios sobrantes en los extremos y de hasta 100 caracteres. Un departamento sin padre es un departamento raíz.

#### Scenario: Departamento raíz
- **WHEN** HR crea un departamento sin padre
- **THEN** la API responde 201 con el departamento, que aparece en la lista como raíz

#### Scenario: Subdepartamento
- **WHEN** HR crea un departamento indicando un padre de su empresa
- **THEN** la API responde 201 y el departamento aparece en la lista bajo ese padre

#### Scenario: Nombre inválido
- **WHEN** el nombre está vacío, solo tiene espacios o pasa de 100 caracteres
- **THEN** la API responde 400 y no se crea nada

#### Scenario: Padre inexistente o de otra empresa
- **WHEN** el padre indicado no existe o pertenece a otra empresa
- **THEN** la API responde 400 con el mismo mensaje en los dos casos y no se crea nada

#### Scenario: Lista de la empresa
- **WHEN** HR pide la lista de departamentos
- **THEN** recibe solo los de su empresa, cada uno con su identificador, nombre y padre

### Requirement: Nombre único entre hermanos
Un departamento SHALL tener un nombre distinto al de sus hermanos, es decir, al de los demás departamentos con el mismo padre o, si no tiene padre, al de los demás departamentos raíz de la empresa, sin distinguir mayúsculas de minúsculas. La base de datos MUST garantizarlo, de modo que dos peticiones simultáneas no puedan repetirlo. Dos departamentos con padres distintos SHALL poder llamarse igual.

#### Scenario: Hermano repetido
- **WHEN** HR crea, renombra o mueve un departamento y el resultado repite el nombre de un hermano, aunque cambien las mayúsculas
- **THEN** la API responde 409 y no cambia nada

#### Scenario: Mismo nombre bajo otro padre
- **WHEN** HR crea un departamento con un nombre que ya existe bajo un padre distinto
- **THEN** la API lo acepta

#### Scenario: Peticiones simultáneas
- **WHEN** dos peticiones crean a la vez un departamento con el mismo nombre bajo el mismo padre
- **THEN** una responde 201 y la otra 409, y queda uno solo

### Requirement: Renombrar y mover un departamento
La API SHALL permitir a HR cambiar el nombre y el padre de un departamento de su empresa con una sola petición. La jerarquía MUST seguir sin ciclos: un departamento no puede quedar bajo sí mismo ni bajo uno de sus descendientes. Dos movimientos simultáneos MUST NOT poder crear un ciclo entre los dos.

#### Scenario: Renombrar
- **WHEN** HR cambia el nombre de un departamento
- **THEN** la API responde 204 y la lista muestra el nombre nuevo

#### Scenario: Mover a otro padre
- **WHEN** HR mueve un departamento bajo otro de su empresa, o lo deja sin padre
- **THEN** la API responde 204 y sus subdepartamentos se mueven con él

#### Scenario: Ciclo
- **WHEN** HR mueve un departamento bajo sí mismo o bajo uno de sus descendientes
- **THEN** la API responde 409 y la jerarquía no cambia

#### Scenario: Movimientos simultáneos
- **WHEN** dos peticiones a la vez ponen cada una de dos departamentos bajo el otro
- **THEN** una responde 204 y la otra 409, y la jerarquía queda sin ciclos

#### Scenario: Sin cambios
- **WHEN** la petición pide el mismo nombre y el mismo padre que ya tiene
- **THEN** la API responde 204 sin cambiar nada

### Requirement: Eliminar un departamento
La API SHALL permitir a HR eliminar un departamento de su empresa que no tenga subdepartamentos ni empleados activos.

#### Scenario: Sin subdepartamentos
- **WHEN** HR elimina un departamento sin subdepartamentos
- **THEN** la API responde 204 y el departamento ya no aparece en la lista

#### Scenario: Con subdepartamentos
- **WHEN** HR elimina un departamento que tiene subdepartamentos
- **THEN** la API responde 409 y no se elimina nada

#### Scenario: Con empleados
- **WHEN** HR elimina un departamento que tiene empleados activos
- **THEN** la API responde 409, la pantalla explica el motivo y no se elimina nada

#### Scenario: Solo quienes están de baja
- **WHEN** HR elimina un departamento donde solo trabajaron personas hoy de baja
- **THEN** la API responde 204 y sus historiales siguen mostrando el nombre

### Requirement: Aislamiento y acceso
Solo el rol HR SHALL poder usar los endpoints de departamentos. Un departamento de otra empresa y uno que no existe MUST dar la misma respuesta 404, sin distinguirlos.

#### Scenario: Departamento de otra empresa
- **WHEN** HR renombra, mueve o elimina un departamento de otra empresa o uno que no existe
- **THEN** la API responde 404 con el mismo contenido en los dos casos y no cambia nada

#### Scenario: Otro rol
- **WHEN** un Company Admin, un Manager o un Employee intenta cualquier operación de departamentos
- **THEN** la API responde 403

#### Scenario: Sin sesión
- **WHEN** alguien sin sesión usa un endpoint de departamentos
- **THEN** la API responde 401

### Requirement: Pantalla de departamentos
La web SHALL ofrecer a HR la pantalla `/departments`, accesible desde el menú «Departamentos» solo para HR, que muestra los departamentos como un árbol y permite crear, renombrar, mover y eliminar. Eliminar MUST pedir una confirmación antes de hacerlo. Los textos SHALL estar en español e inglés.

#### Scenario: Árbol
- **WHEN** HR abre `/departments`
- **THEN** ve los departamentos de su empresa anidados bajo sus padres

#### Scenario: Eliminar con confirmación
- **WHEN** HR pide eliminar un departamento
- **THEN** la web muestra una confirmación con su nombre, y solo al confirmarla se elimina

#### Scenario: Rechazo de la API
- **WHEN** la API rechaza un cambio por nombre repetido, ciclo o subdepartamentos
- **THEN** la pantalla explica el motivo y no cambia nada

#### Scenario: Otro rol
- **WHEN** alguien que no es HR abre `/departments`
- **THEN** no ve la pantalla ni la entrada del menú

#### Scenario: API caída
- **WHEN** la API no responde
- **THEN** la pantalla avisa de que el servicio no está disponible

### Requirement: Caracteres del nombre de departamento
El nombre de un departamento MUST NOT contener caracteres de control ni caracteres Unicode incompletos, y SHALL guardarse en forma compuesta (NFC), de modo que dos formas de escribir una tilde cuenten como el mismo nombre. El límite de 100 caracteres se mide sobre la forma compuesta.

#### Scenario: Carácter de control
- **WHEN** HR crea o actualiza un departamento con un carácter de control dentro del nombre
- **THEN** la API responde 400 y no cambia nada

#### Scenario: Tilde escrita de otra forma
- **WHEN** HR repite bajo el mismo padre un nombre que solo difiere en cómo se codifica una tilde
- **THEN** la API responde 409
