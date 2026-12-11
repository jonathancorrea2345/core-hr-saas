# Design

## Context

El alta individual (`EmployeeAdministration.CreateAsync`) ya valida los datos, resuelve el jefe por correo, comprueba ciclos, crea el historial inicial, audita y vincula la cuenta que esperaba a esa persona, todo dentro de una transacción que bloquea la empresa. La importación debe dar el mismo resultado por cada fila, pero en una sola transacción y sin crear nada si alguna fila falla.

## Goals / Non-Goals

**Goals:**
- Importar hasta 1.000 empleados todo o nada, con todos los errores por fila.
- Reutilizar las reglas del alta, sin copiarlas.
- Que los jefes puedan venir en el mismo archivo, en cualquier orden.

**Non-Goals:**
- Actualizar empleados existentes, importar bajas, historial anterior o fotos.
- Vista previa en dos pasos, importaciones parciales o en segundo plano.
- Otros formatos (Excel) o separadores distintos de la coma.

## Decisions

- **Fases dentro de una sola transacción con el candado de la empresa.** (1) Leer el CSV a filas con su número; (2) resolver nombres a ids con consultas de la empresa cargadas una vez (departamentos, cargos, tipos de documento, correos y documentos existentes); (3) validar cada fila con las mismas funciones de dominio del alta y acumular errores; (4) si hay errores, revertir y responder 400; (5) si no, crear los empleados y sus jefes. El candado de la empresa serializa la importación frente a altas individuales y evita duplicados concurrentes; la base de datos sigue siendo la última defensa por sus índices únicos, y una violación se informa como el mismo error de duplicado.
- **Jefes en dos pasadas.** Los empleados se crean primero sin jefe y luego se asigna `ManagerId`, o se crean en orden topológico. Se prefiere calcular el orden antes de insertar para no tocar un empleado dos veces, y detectar ciclos con `Hierarchy.WouldCreateCycle` sobre el mapa existente más las filas del archivo.
- **Un método de importación, no mil `CreateAsync`.** `CreateAsync` abre su propia transacción y bloquea la empresa; se extrae la parte que prepara y valida un empleado a un método compartido que `CreateAsync` y la importación usan, de modo que las reglas del alta viven en un solo lugar (invariantes: normalización de textos, unicidad sin mayúsculas ni invisibles, historial inicial, auditoría `employee.created`, vínculo con la cuenta en espera).
- **CSV leído a mano, sin paquete nuevo.** `Domain`, `Application` y `Contracts` no admiten paquetes; el formato es simple (RFC 4180: comillas, comas y saltos dentro de comillas). El lector vive en `Infrastructure` y tiene pruebas de sus casos límite. Si resultara frágil, se evalúa un paquete solo en `Infrastructure`.
- **Referencias por nombre.** Comparación sin mayúsculas ni tildes, la misma que usa la búsqueda. Para departamentos, un nombre que coincide con más de uno es un error explícito, porque la jerarquía permite repetirlos.
- **Límites.** 1 MB y 1.000 filas, comprobados antes de leer todo el cuerpo; la web lo repite antes de enviarlo a la API, como con la foto.
- **Errores.** Una lista de `{ row, column, reason }` con códigos estables que la web traduce; la API no devuelve el contenido de la celda, para no reflejar datos personales en la respuesta ni en los registros.
- **Web.** Formulario `multipart` con protección antifalsificación que envía el archivo a la API con el token de la sesión; la pantalla muestra el resultado en la misma respuesta. La tabla de errores se desplaza dentro de su marco, como el organigrama.

## Risks / Trade-offs

- **Transacción larga con el candado de la empresa:** 1.000 filas bloquean altas de esa empresa unos segundos; se mide con una prueba de 1.000 filas y se acepta mientras quede en pocos segundos.
- **Nombres ambiguos o con tildes distintas:** se informan como errores de la fila en vez de adivinar.
- **Datos personales en el archivo:** el contenido no se guarda ni se audita; solo se audita cada empleado creado, como en el alta.
- **Fórmulas en hojas de cálculo:** la importación guarda el texto tal cual, como el alta; el riesgo aparece solo si alguien exporta a una hoja, y no hay exportación todavía (se revisa en la entrega de privacidad).
