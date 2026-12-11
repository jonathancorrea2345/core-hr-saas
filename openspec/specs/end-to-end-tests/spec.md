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

### Requirement: Recorrido de la foto y del organigrama dibujado
La suite SHALL verificar que un Employee con cuenta sube su foto desde «Mi perfil», la ve en su perfil y en la tarjeta del organigrama, y que un compañero sin foto aparece con sus iniciales; que un archivo no admitido se rechaza con un mensaje; y que el organigrama dibujado se usa a 390 píxeles sin que la página se desplace de lado.

#### Scenario: Subir la foto y verla en el organigrama
- **WHEN** un Employee con cuenta sube un PNG válido en «Mi perfil» y abre el organigrama
- **THEN** su tarjeta muestra la imagen y la de un compañero sin foto muestra sus iniciales

#### Scenario: Archivo no admitido
- **WHEN** intenta subir un archivo de texto
- **THEN** la pantalla muestra el rechazo y su foto anterior sigue igual

#### Scenario: Quitar la foto
- **WHEN** quita su foto
- **THEN** su tarjeta vuelve a mostrar las iniciales

#### Scenario: Pantalla estrecha
- **WHEN** abre el organigrama a 390 px
- **THEN** la página no se desplaza de lado

### Requirement: Recorrido de importación
La suite SHALL verificar que HR descarga la plantilla, sube un archivo con un error sin que se importe nada y luego el archivo corregido.

#### Scenario: Corregir y volver a subir
- **WHEN** HR sube un archivo con una fila inválida y después el mismo archivo corregido, con un jefe y su reporte
- **THEN** la pantalla muestra primero el error y no crea a nadie, y después importa a los dos con su jefe asignado

### Requirement: Recorrido de privacidad
La suite SHALL verificar que HR descarga los datos de un empleado, lo da de baja y lo anonimiza, e incluir la confirmación en la comprobación de 390 píxeles.

#### Scenario: Exportar y anonimizar
- **WHEN** HR descarga los datos de un empleado que creó, lo da de baja y confirma la anonimización
- **THEN** el archivo contenía su nombre, y la ficha ya no lo muestra ni ofrece reingresarlo

### Requirement: Recorrido de noticias
La suite SHALL verificar que el Company Admin publica una noticia con imagen y un enlace, que un Employee la lee sin poder modificarla, y que el Company Admin la edita y la elimina, e incluir la lectura en la comprobación de 390 píxeles.

#### Scenario: Publicar, leer, editar y eliminar
- **WHEN** el Company Admin publica una noticia con imagen y enlace, un Employee la abre, y después el Company Admin la edita y la elimina
- **THEN** el Employee ve el título, la imagen y el enlace sin opciones de modificar, la lista muestra el título nuevo tras editar, y la noticia desaparece al eliminarla
