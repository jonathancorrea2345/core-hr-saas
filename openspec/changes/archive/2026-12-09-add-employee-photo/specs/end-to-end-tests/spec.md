# Spec Delta

## ADDED Requirements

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
