# user-invitations Specification

## Purpose

Permite al Company Admin invitar a una persona a su empresa con un rol, y a esa persona definir su propia contraseña con un enlace de un solo uso que recibe por correo y que vence. Incluye la lista de cuentas de la empresa con su estado y las pantallas web de la invitación.

## Requirements

### Requirement: Invitar a una persona
La API SHALL permitir al Company Admin invitar a una persona con su correo y un rol de empresa. La empresa MUST salir del usuario autenticado y nunca de la petición, y la cuenta creada MUST NOT tener contraseña hasta que la invitación se acepte.

#### Scenario: Invitación correcta
- **WHEN** un Company Admin invita a un correo nuevo con el rol HR
- **THEN** se crea en su empresa una cuenta con ese rol, sin contraseña, y se envía el correo con el enlace

#### Scenario: Rol de empresa
- **WHEN** el Company Admin elige Company Admin, HR, Manager o Employee
- **THEN** la API acepta la invitación con ese rol

#### Scenario: Rol no permitido
- **WHEN** la petición pide el rol Platform Admin o un rol que no existe
- **THEN** la API la rechaza y no crea ninguna cuenta

#### Scenario: Correo vacío o mal formado
- **WHEN** el correo falta o no es un correo
- **THEN** la API la rechaza sin crear nada ni enviar nada

#### Scenario: Correo con cuenta
- **WHEN** el correo ya tiene una cuenta, de la empresa que invita o de cualquier otra
- **THEN** la API responde un conflicto con el mismo mensaje en ambos casos, sin decir en qué empresa existe, y no envía nada

#### Scenario: Otro rol
- **WHEN** una persona que no es Company Admin intenta invitar
- **THEN** la API la rechaza como no autorizada y no crea nada

#### Scenario: Sin sesión
- **WHEN** alguien sin sesión intenta invitar
- **THEN** la API la rechaza como no autenticada

#### Scenario: Envío fallido
- **WHEN** la cuenta se crea pero el correo no puede enviarse
- **THEN** la API lo informa al Company Admin, la cuenta queda pendiente y la invitación puede reenviarse

#### Scenario: Auditoría
- **WHEN** se crea una invitación
- **THEN** queda registrado quién invitó, cuándo, a qué cuenta y con qué rol

### Requirement: Correo de invitación
El correo SHALL contener un enlace a la web que sirve una sola vez y vence 7 días después de generarse. El correo MUST estar en el idioma por defecto de la empresa que invita, y el enlace MUST armarse con la dirección configurada de la web, nunca con la de la petición.

#### Scenario: Idioma de la empresa
- **WHEN** se envía la invitación desde una empresa cuyo idioma por defecto es inglés
- **THEN** el correo está en inglés

#### Scenario: Enlace de la web
- **WHEN** se envía la invitación
- **THEN** el enlace lleva a la pantalla de aceptar invitación de la web, con el correo y el código del enlace

### Requirement: Aceptar la invitación
La API SHALL permitir definir la contraseña de una cuenta pendiente con el código de un enlace vigente. El enlace MUST servir una sola vez, la contraseña MUST cumplir las mismas reglas que al cambiarla, y cualquier causa de rechazo del enlace MUST dar el mismo resultado.

#### Scenario: Aceptación correcta
- **WHEN** se envía una contraseña válida con un enlace vigente y sin usar
- **THEN** la cuenta queda activa con esa contraseña, sin obligación de cambiarla, y la persona puede iniciar sesión

#### Scenario: Enlace usado
- **WHEN** se usa por segunda vez un enlace que ya sirvió
- **THEN** la API lo rechaza como enlace no válido o vencido y la contraseña no cambia

#### Scenario: Enlace vencido
- **WHEN** se usa un enlace después de 7 días de generado
- **THEN** la API lo rechaza como enlace no válido o vencido

#### Scenario: Enlace falso o de otra cuenta
- **WHEN** se envía un código que no corresponde al correo, o un correo que no existe
- **THEN** la API da el mismo rechazo de enlace no válido o vencido, sin revelar si la cuenta existe

#### Scenario: Enlace de recuperación
- **WHEN** se usa el código de un enlace de recuperación de contraseña como si fuera una invitación
- **THEN** la API lo rechaza como enlace no válido o vencido

#### Scenario: Cuenta ya activa
- **WHEN** se usa un enlace de invitación de una cuenta que ya tiene contraseña
- **THEN** la API lo rechaza como enlace no válido o vencido y la contraseña no cambia

#### Scenario: Contraseña inválida
- **WHEN** la contraseña no cumple las reglas
- **THEN** la API la rechaza con el motivo y el enlace sigue sirviendo hasta que venza

### Requirement: Lista de cuentas de la empresa
La API SHALL listar al Company Admin las cuentas de su empresa con su correo, rol y estado, que es pendiente mientras la cuenta no tiene contraseña, activa después y desactivada cuando el Company Admin la desactivó, sea cual fuere el estado anterior. La lista MUST mostrar solo las cuentas de la empresa del usuario autenticado.

#### Scenario: Cuentas de la empresa
- **WHEN** el Company Admin pide la lista
- **THEN** ve las cuentas de su empresa, cada una con su correo, rol y estado

#### Scenario: Cuenta desactivada
- **WHEN** una cuenta de la empresa está desactivada
- **THEN** la lista la muestra con el estado desactivada

#### Scenario: Otra empresa
- **WHEN** existen cuentas de otras empresas
- **THEN** ninguna aparece en la lista

#### Scenario: Otro rol
- **WHEN** una persona que no es Company Admin pide la lista
- **THEN** la API la rechaza como no autorizada

### Requirement: Reenviar la invitación
La API SHALL permitir al Company Admin reenviar la invitación de una cuenta pendiente de su empresa, con un enlace nuevo. El enlace anterior MUST seguir sirviendo hasta que alguno de los dos se use.

#### Scenario: Reenvío
- **WHEN** el Company Admin reenvía la invitación de una cuenta pendiente
- **THEN** se envía un correo nuevo con un enlace nuevo

#### Scenario: Un solo uso entre los dos
- **WHEN** la persona usa uno de los dos enlaces
- **THEN** el otro deja de servir

#### Scenario: Cuenta activa
- **WHEN** se intenta reenviar la invitación de una cuenta que ya tiene contraseña
- **THEN** la API lo rechaza y no envía nada

#### Scenario: Cuenta de otra empresa
- **WHEN** el identificador pertenece a una cuenta de otra empresa o no existe
- **THEN** la API responde que no existe, sin distinguir los dos casos

### Requirement: Pantallas de invitación en la web
La web SHALL ofrecer al Company Admin la pantalla de usuarios con la lista, el formulario de invitar y el reenvío, y a quien recibe la invitación una pantalla accesible sin sesión para definir su contraseña, con todos sus textos en español e inglés. La pantalla de aceptar MUST NOT enviar el código del enlace a otros sitios ni devolver la contraseña escrita.

#### Scenario: Pantalla de usuarios
- **WHEN** el Company Admin abre la pantalla de usuarios
- **THEN** ve las cuentas de su empresa con su estado y puede invitar o reenviar desde allí

#### Scenario: Otro rol
- **WHEN** una persona que no es Company Admin abre la pantalla de usuarios
- **THEN** la web la lleva a la página de no encontrado, como las demás pantallas de otro rol

#### Scenario: Invitar desde la pantalla
- **WHEN** el Company Admin envía el formulario con un correo y un rol
- **THEN** la web lo informa y la cuenta aparece en la lista como pendiente

#### Scenario: Invitación rechazada
- **WHEN** la API rechaza la invitación
- **THEN** la web muestra el motivo, conserva lo escrito en el correo y no deja nada pendiente

#### Scenario: Aceptar la invitación
- **WHEN** la persona abre el enlace del correo y envía una contraseña válida
- **THEN** la web confirma que la cuenta quedó activa y la lleva a iniciar sesión

#### Scenario: Enlace no válido
- **WHEN** el enlace es falso, vencido o ya usado
- **THEN** la web lo informa sin revelar nada de la cuenta e indica que pida una invitación nueva al administrador

#### Scenario: Contraseña rechazada
- **WHEN** la contraseña no cumple las reglas
- **THEN** el formulario muestra el motivo y no devuelve la contraseña escrita

#### Scenario: Código del enlace
- **WHEN** la pantalla de aceptar se muestra con el código en la dirección
- **THEN** la respuesta indica al navegador que no envíe esa dirección como origen a otros sitios

#### Scenario: Sin sesión
- **WHEN** alguien sin sesión abre la pantalla de aceptar la invitación
- **THEN** puede usarla sin que se le pida iniciar sesión

### Requirement: Cuenta desactivada
Una cuenta desactivada MUST NOT aceptar una invitación ni recibir una invitación reenviada.

#### Scenario: Aceptar con una cuenta desactivada
- **WHEN** se usa el enlace de una invitación de una cuenta que fue desactivada
- **THEN** la API lo rechaza como enlace no válido o vencido y la contraseña no se define

#### Scenario: Reenviar a una cuenta desactivada
- **WHEN** se intenta reenviar la invitación de una cuenta desactivada
- **THEN** la API lo rechaza como conflicto y no envía nada
