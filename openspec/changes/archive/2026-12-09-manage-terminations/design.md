# Design

## Context

Ver `proposal.md`. Hoy el empleado siempre tiene cargo y departamento, protegidos por claves foráneas con `ON DELETE RESTRICT`, y su historial es una serie de entradas con una por día.

## Goals / Non-Goals

**Goals:** registrar bajas y reingresos sin perder historia y sin cambiar cómo se protegen departamentos y cargos.

**Non-Goals:** tareas programadas, bajas futuras y vínculo con las cuentas de usuario.

## Decisions

- **Quien está de baja queda sin cargo, departamento ni jefe.** Así las claves foráneas actuales ya permiten eliminar lo que nadie usa. Una restricción de la base exige cargo y departamento a los activos. Alternativa descartada: conservar los valores y cambiar las claves, que obliga a reemplazar la protección de la base por comprobaciones en el código.
- **El empleado guarda `terminated_on`** (vacío si está activo), para filtrar y restringir sin cruces.
- **Las bajas van en su propia tabla** (`employee_terminations`: fecha, motivo y fecha de reingreso), con una sola abierta por empleado. Las entradas del historial no cambian de forma, y la consulta une ambas. Alternativa descartada: una entrada de tipo «baja», que choca con la regla de una entrada por día.
- **Las reglas del historial se aplican por período.** Correcciones y desaparición de entradas no miran más atrás del último reingreso.
- **Anular** es reingresar con la fecha de la baja: se borra la baja y, si la situación indicada difiere de la última entrada, se registra como un cambio de ese día. Pedir la situación evita depender de un cargo o departamento que ya se eliminó.
- **La baja y el reingreso bloquean la fila de la empresa**, como el alta y la edición, para que no se formen ciclos ni se asigne como jefe a quien se está yendo.
- **Operaciones propias en la API** (`POST /employees/{id}/termination` y `/rehire`), no campos de la edición: tienen reglas y datos distintos.

## Risks / Trade-offs

- [Anular una baja no devuelve los reportes] → HR los reasigna a mano; se avisa en la pantalla.
- [Una baja atrasada puede rechazarse porque un reporte cambió después] → HR usa una fecha posterior a ese cambio.
- [Quien todavía no ingresó no se puede dar de baja hasta que ingrese] → aceptado en el MVP.
- [Un cargo o departamento eliminado ya no se puede preseleccionar al reingresar] → se elige otro.

## Migration Plan

Una migración agrega `terminated_on`, permite vacío en cargo y departamento con la restricción para los activos, y crea la tabla de bajas con su política y permisos. Los empleados existentes quedan activos.
