# end-to-end-tests Specification

## Purpose

Verifica desde un navegador real que la aplicación completa permite realizar sus recorridos principales.

## Requirements

### Requirement: Ejecución contra la aplicación levantada
La suite SHALL ejecutarse contra una instancia en marcha cuya dirección se le indique. Sin esa dirección, sus pruebas MUST quedar omitidas sin hacer fallar la ejecución general. La suite MUST poder repetirse sobre la misma base de datos.

#### Scenario: Sin aplicación configurada
- **WHEN** se ejecutan todas las pruebas sin indicar la dirección
- **THEN** las de extremo a extremo aparecen como omitidas

#### Scenario: Segunda ejecución
- **WHEN** la suite se ejecuta dos veces seguidas sobre la misma base
- **THEN** pasa las dos veces

### Requirement: Recorrido de sesión
La suite SHALL verificar el inicio y el cierre de sesión.

#### Scenario: Credenciales válidas e inválidas
- **WHEN** se intenta entrar con credenciales inválidas, luego con válidas y después se cierra la sesión
- **THEN** el primer intento muestra un error, el segundo entra y al final una página protegida pide iniciar sesión

### Requirement: Recorrido de invitación
La suite SHALL verificar la invitación de un usuario y su aceptación con el enlace recibido por correo.

#### Scenario: Invitar a una persona de HR
- **WHEN** un Company Admin invita un correo y se acepta el enlace recibido definiendo una contraseña
- **THEN** esa persona inicia sesión con rol HR

### Requirement: Recorrido de organización
La suite SHALL verificar que HR crea, renombra y elimina departamentos y cargos.

#### Scenario: Ciclo completo
- **WHEN** HR crea, renombra y elimina un departamento y un cargo
- **THEN** cada cambio se ve en la lista correspondiente

### Requirement: Pantallas estrechas sin desborde
La suite SHALL verificar a 390 px de ancho que las pantallas que recorre no se desplazan horizontalmente.

#### Scenario: Pantalla que desborda
- **WHEN** una pantalla recorrida es más ancha que el área visible
- **THEN** la prueba falla indicando cuál

### Requirement: Ejecución en la integración continua
La integración continua SHALL ejecutar la suite en cada cambio enviado, en un trabajo separado. Si falla, MUST conservar las capturas y los registros de la aplicación.

#### Scenario: Fallo de un recorrido
- **WHEN** un recorrido falla en la integración continua
- **THEN** el trabajo falla y las capturas y registros quedan disponibles

### Requirement: Recorrido de empleados
La suite SHALL verificar que HR crea un empleado, lo encuentra con los filtros y lo edita, e incluir sus pantallas en la comprobación de 390 píxeles.

#### Scenario: Alta, búsqueda y edición
- **WHEN** HR crea un empleado, lo busca por su apellido y cambia su teléfono
- **THEN** la lista lo muestra y la ficha conserva el teléfono nuevo

### Requirement: Recorrido de jefes e historial
La suite SHALL verificar que HR asigna un jefe, cambia un cargo y ve el historial, e incluir esas pantallas en la comprobación de 390 píxeles.

#### Scenario: Jefe y ascenso
- **WHEN** HR asigna un jefe a un empleado que creó y luego cambia su cargo
- **THEN** la ficha muestra el jefe y las entradas del historial

### Requirement: Recorrido de baja y reingreso
La suite SHALL verificar que HR da de baja a un jefe reasignando sus reportes y lo reingresa, e incluir esas pantallas en la comprobación de 390 píxeles.

#### Scenario: Baja y regreso
- **WHEN** HR da de baja a un empleado que creó y luego lo reingresa
- **THEN** desaparece de la lista de activos, vuelve a aparecer y su historial muestra ambos hechos

### Requirement: Recorrido del Manager y del Employee
La suite SHALL verificar que un Manager ve a su equipo sin datos personales y que un Employee ve su perfil y edita su contacto, e incluir esas pantallas en la comprobación de 390 píxeles.

#### Scenario: Equipo y perfil
- **WHEN** HR da de alta a un Manager con un reporte, ambos con cuenta, y cada uno inicia sesión
- **THEN** el Manager ve a su reporte sin su teléfono y el Employee edita el suyo y lo ve guardado

### Requirement: Recorrido del organigrama
La suite SHALL verificar que un Employee ve el organigrama de su empresa, expande un nodo y encuentra a una persona por su nombre, e incluir la pantalla en la comprobación de 390 píxeles.

#### Scenario: Ver y buscar
- **WHEN** HR da de alta a un jefe con un reporte y un Employee con cuenta abre el organigrama
- **THEN** expande al jefe, ve a su reporte con su cargo, y al buscar el nombre del reporte el camino queda abierto y la persona marcada
