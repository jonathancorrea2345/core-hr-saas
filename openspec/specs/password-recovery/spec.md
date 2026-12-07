# password-recovery Specification

## Purpose

Permite a una persona sin sesión recuperar su contraseña con un enlace de un solo uso que recibe por correo y que vence, sin revelar si la cuenta existe. Incluye las pantallas web de la recuperación. El mismo envío de correo y enlace sirven a las invitaciones de usuarios.

## Requirements

### Requirement: Solicitud de recuperación
La API SHALL permitir a una persona sin sesión pedir la recuperación de su contraseña con su correo. La respuesta MUST ser la misma exista o no la cuenta, y MUST NOT enviarse correo a una cuenta cuya empresa esté suspendida.

#### Scenario: Cuenta existente
- **WHEN** se pide la recuperación con el correo de una cuenta de una empresa activa
- **THEN** la API responde que, si la cuenta existe, se enviará un correo, y envía el correo con el enlace

#### Scenario: Cuenta inexistente
- **WHEN** se pide la recuperación con un correo que no pertenece a ninguna cuenta
- **THEN** la API da exactamente la misma respuesta que para una cuenta existente y no envía ningún correo

#### Scenario: Empresa suspendida
- **WHEN** se pide la recuperación con el correo de una cuenta de una empresa suspendida
- **THEN** la API da la misma respuesta y no envía ningún correo

#### Scenario: Platform Admin
- **WHEN** el Platform Admin pide la recuperación
- **THEN** recibe el correo, porque no depende del estado de ninguna empresa

#### Scenario: Correo vacío o mal formado
- **WHEN** se pide la recuperación sin correo o con un valor que no es un correo
- **THEN** la API rechaza la petición sin enviar nada

### Requirement: Correo de recuperación
El correo SHALL contener un enlace a la web que sirve una sola vez y vence 1 hora después de pedirse. El correo MUST estar en el idioma por defecto de la empresa de la cuenta, y en español para el Platform Admin.

#### Scenario: Idioma de la empresa
- **WHEN** se envía el correo a una cuenta de una empresa cuyo idioma por defecto es inglés
- **THEN** el correo está en inglés

#### Scenario: Platform Admin
- **WHEN** se envía el correo al Platform Admin
- **THEN** el correo está en español

#### Scenario: Enlace de la web
- **WHEN** se envía el correo
- **THEN** el enlace lleva a la pantalla de restablecer contraseña de la web, con el correo y el código del enlace

### Requirement: Restablecimiento de la contraseña
La API SHALL permitir definir una contraseña nueva con el código de un enlace vigente. El enlace MUST servir una sola vez, y la contraseña nueva MUST cumplir las mismas reglas que al cambiarla.

#### Scenario: Restablecimiento correcto
- **WHEN** se envía una contraseña válida con un enlace vigente y sin usar
- **THEN** la contraseña cambia y la persona puede iniciar sesión con ella

#### Scenario: Enlace usado
- **WHEN** se usa por segunda vez un enlace que ya sirvió
- **THEN** la API lo rechaza como enlace no válido o vencido y la contraseña no cambia

#### Scenario: Enlace vencido
- **WHEN** se usa un enlace después de 1 hora de pedido
- **THEN** la API lo rechaza como enlace no válido o vencido y la contraseña no cambia

#### Scenario: Enlace falso o de otra cuenta
- **WHEN** se envía un código que no corresponde al correo, o un correo que no existe
- **THEN** la API da el mismo rechazo de enlace no válido o vencido, sin revelar si la cuenta existe

#### Scenario: Contraseña inválida
- **WHEN** la contraseña nueva no cumple las reglas
- **THEN** la API la rechaza con el motivo y el enlace sigue sirviendo hasta que venza

#### Scenario: Bloqueo temporal
- **WHEN** la cuenta estaba bloqueada por intentos fallidos y se restablece su contraseña
- **THEN** el bloqueo termina y los intentos fallidos acumulados se olvidan

#### Scenario: Contraseña inicial pendiente
- **WHEN** una cuenta que debía cambiar su contraseña inicial restablece su contraseña
- **THEN** la obligación termina, porque la contraseña ya la definió la propia persona

#### Scenario: Sesiones anteriores
- **WHEN** se restablece la contraseña
- **THEN** los tokens emitidos antes dejan de aceptarse

### Requirement: Pantallas de recuperación en la web
La web SHALL ofrecer una pantalla para pedir la recuperación y otra para definir la contraseña nueva, accesibles sin sesión, con un enlace desde el inicio de sesión y todos sus textos en español e inglés. La pantalla de pedir MUST mostrar siempre el mismo mensaje, y la de restablecer MUST NOT enviar el código del enlace a otros sitios.

#### Scenario: Pedir la recuperación
- **WHEN** la persona envía su correo en la pantalla de recuperar contraseña
- **THEN** la web muestra el mismo aviso de que, si la cuenta existe, recibirá un correo, exista o no

#### Scenario: Enlace desde el inicio de sesión
- **WHEN** la persona abre el inicio de sesión
- **THEN** ve un enlace a la pantalla de recuperar contraseña

#### Scenario: Definir la contraseña
- **WHEN** la persona abre el enlace del correo y envía una contraseña válida
- **THEN** la web confirma el cambio y la lleva a iniciar sesión

#### Scenario: Enlace no válido
- **WHEN** el enlace es falso, vencido o ya usado
- **THEN** la web lo informa y ofrece pedir otro, sin revelar nada de la cuenta

#### Scenario: Contraseña rechazada
- **WHEN** la contraseña nueva no cumple las reglas
- **THEN** el formulario muestra el motivo y no devuelve la contraseña escrita

#### Scenario: Código del enlace
- **WHEN** la pantalla de restablecer se muestra con el código en la dirección
- **THEN** la respuesta indica al navegador que no envíe esa dirección como origen a otros sitios

#### Scenario: Sin sesión
- **WHEN** alguien sin sesión abre cualquiera de las dos pantallas
- **THEN** puede usarlas sin que se le pida iniciar sesión

### Requirement: Cuenta desactivada
Una cuenta desactivada MUST NOT recibir el enlace de recuperación ni poder restablecer su contraseña, y la respuesta MUST ser la misma que para una cuenta que no existe.

#### Scenario: Solicitud de una cuenta desactivada
- **WHEN** se pide la recuperación del correo de una cuenta desactivada
- **THEN** la API responde lo mismo que para cualquier cuenta y no envía ningún correo

#### Scenario: Enlace anterior a la desactivación
- **WHEN** se usa un enlace de recuperación enviado antes de desactivar la cuenta
- **THEN** la API lo rechaza como enlace no válido o vencido y la contraseña no cambia
