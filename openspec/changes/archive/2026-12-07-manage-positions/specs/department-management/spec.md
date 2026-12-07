# department-management Specification

## ADDED Requirements

### Requirement: Caracteres del nombre de departamento
El nombre de un departamento MUST NOT contener caracteres de control ni caracteres Unicode incompletos, y SHALL guardarse en forma compuesta (NFC), de modo que dos formas de escribir una tilde cuenten como el mismo nombre. El límite de 100 caracteres se mide sobre la forma compuesta.

#### Scenario: Carácter de control
- **WHEN** HR crea o actualiza un departamento con un carácter de control dentro del nombre
- **THEN** la API responde 400 y no cambia nada

#### Scenario: Tilde escrita de otra forma
- **WHEN** HR repite bajo el mismo padre un nombre que solo difiere en cómo se codifica una tilde
- **THEN** la API responde 409
