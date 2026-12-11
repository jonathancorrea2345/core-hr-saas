# Spec Delta

## ADDED Requirements

### Requirement: Noticias demo
Cuando la carga está habilitada, el sistema SHALL cargar entre 2 y 4 noticias ficticias en cada empresa ficticia, al menos una con un enlace `https://` en el texto y al menos una con una imagen. Solo SHALL cargarlas en una empresa sin noticias, y MUST NOT crear una noticia que otra carga ya creó.

#### Scenario: Primer arranque
- **WHEN** la API arranca con la carga habilitada
- **THEN** cada empresa ficticia tiene sus noticias, una con enlace y una con imagen

#### Scenario: Segundo arranque
- **WHEN** el Company Admin ha editado o eliminado una noticia demo y la API arranca otra vez
- **THEN** no se crea ni se modifica ninguna noticia
