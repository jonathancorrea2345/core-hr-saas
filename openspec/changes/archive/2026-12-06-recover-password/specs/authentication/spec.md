# Spec Delta

## MODIFIED Requirements

### Requirement: Revalidación en cada petición
En cada petición autenticada, la API MUST comprobar que la cuenta sigue existiendo, que su empresa no está suspendida y que el token corresponde al sello de seguridad actual de la cuenta, aunque el token siga vigente. El sello cambia cada vez que la contraseña cambia.

#### Scenario: Empresa suspendida con sesión abierta
- **WHEN** se suspende una empresa y una de sus cuentas hace una petición con un token vigente
- **THEN** la API rechaza la petición como no autenticada

#### Scenario: Cuenta inexistente
- **WHEN** una petición llega con un token vigente de una cuenta que ya no existe
- **THEN** la API rechaza la petición como no autenticada

#### Scenario: Empresa reactivada
- **WHEN** se reactiva la empresa
- **THEN** las peticiones con un token vigente vuelven a aceptarse

#### Scenario: Platform Admin
- **WHEN** el Platform Admin hace una petición
- **THEN** no depende del estado de ninguna empresa

#### Scenario: Token anterior a un cambio de contraseña
- **WHEN** la contraseña de una cuenta cambia y llega una petición con un token emitido antes del cambio
- **THEN** la API rechaza la petición como no autenticada

#### Scenario: Token sin sello
- **WHEN** llega una petición con un token vigente que no lleva el sello de seguridad
- **THEN** la API rechaza la petición como no autenticada

### Requirement: Cambio obligatorio de la contraseña inicial
Una cuenta creada con una contraseña que definió otra persona SHALL cambiarla antes de hacer cualquier otra cosa. Mientras no lo haga, la API MUST rechazar toda petición salvo consultar su cuenta y cambiar la contraseña. Al cambiar la contraseña la API MUST devolver un token nuevo, con la misma forma que el del inicio de sesión, y el token anterior deja de aceptarse.

#### Scenario: Petición antes de cambiarla
- **WHEN** una cuenta con contraseña inicial intenta otra operación
- **THEN** la API la rechaza e indica que debe cambiar su contraseña

#### Scenario: Cambio correcto
- **WHEN** la cuenta envía su contraseña actual y una nueva contraseña válida
- **THEN** la contraseña cambia, la obligación termina, la API devuelve un token nuevo con el que la cuenta puede operar con normalidad, y el token anterior deja de aceptarse

#### Scenario: Contraseña actual incorrecta
- **WHEN** la cuenta envía una contraseña actual incorrecta
- **THEN** se rechaza, la contraseña no cambia y el token actual sigue siendo válido

#### Scenario: Contraseña nueva inválida
- **WHEN** la contraseña nueva no cumple las reglas, o es igual a la actual
- **THEN** se rechaza, la obligación sigue en pie y el token actual sigue siendo válido

#### Scenario: Cambio sin obligación
- **WHEN** una cuenta que no tiene la obligación cambia su contraseña con datos correctos
- **THEN** la contraseña cambia y la API devuelve un token nuevo

#### Scenario: Sin autenticación
- **WHEN** se intenta cambiar la contraseña sin sesión
- **THEN** la API rechaza la petición
