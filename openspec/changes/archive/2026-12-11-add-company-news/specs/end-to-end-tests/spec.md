# Spec Delta

## ADDED Requirements

### Requirement: Recorrido de noticias
La suite SHALL verificar que el Company Admin publica una noticia con imagen y un enlace, que un Employee la lee sin poder modificarla, y que el Company Admin la edita y la elimina, e incluir la lectura en la comprobación de 390 píxeles.

#### Scenario: Publicar, leer, editar y eliminar
- **WHEN** el Company Admin publica una noticia con imagen y enlace, un Employee la abre, y después el Company Admin la edita y la elimina
- **THEN** el Employee ve el título, la imagen y el enlace sin opciones de modificar, la lista muestra el título nuevo tras editar, y la noticia desaparece al eliminarla
