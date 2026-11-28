# **Admin Parameters (US09 and US10)**

Documento de dos tareas del backend: la tabla `admin_parameters`, con el motor leyendo de ella, y `GET /api/parameters`.

## **1. Status**

| Pieza | Estado al 2026-11-27 |
|:--|:--|
| Tabla `admin_parameters` y su migración (`20261128032855_AddAdminParameters`) | Hecho. |
| La simulación lee de la tabla los rangos del Bono del Buen Pagador | Hecho. |
| `GET /api/parameters` (público) | Hecho. |
| `PUT` de la tasa (US09) y de los rangos (US10) | Pendiente (sección 6). |
| Vista previa antes de publicar (US11) | Pendiente. |

## **2. Table**

Columnas: `key` (clave primaria), `value` (`jsonb`) y `effective_from` (fecha desde la que rige el valor). Hay una fila por parámetro y la tabla solo acepta estas dos claves, las mismas que usa el historial de US12 (`parameter_changes`):

| Clave | Valor | Valor inicial | Origen |
|:--|:--|:--|:--|
| `annualEffectiveRate` | Número, como fracción. | `0.0885` (8.85 %) | TEA de referencia acordada por el equipo para la Landing, la app y la API. |
| `goodPayerBonusRanges` | Lista de `{ "minPrice", "maxPrice", "bonus" }`. | Hasta 200 000: 26 400. De 200 000 a 300 000: 18 200. De 300 000 a 400 000: 10 000. | La tabla que el motor ya usaba, tomada del simulador de la Landing. **No es una tabla oficial del Fondo Mivivienda** y falta confirmarla. |

La migración inserta las dos filas una sola vez. No se usó `HasData` de EF para que una migración posterior no pueda sobrescribir lo que guarde el administrador. `effective_from` inicial es el momento en que cada base aplica la migración.

## **3. Range Rules**

- El precio mínimo y el máximo están **incluidos**.
- Si dos rangos comparten un precio, se aplica el **rango menor**.
- Un precio fuera de todos los rangos no recibe bono. Con la lista vacía, ninguna simulación recibe bono.

Con los valores iniciales el resultado es el mismo que antes: 200 000 recibe 26 400 y 200 000.01 recibe 18 200.

## **4. How the Simulation Reads the Table**

- `POST /api/simulations` lee los rangos **en cada simulación** (`IBonusTierSource`, que en la API es `AdminParameterStore`). Un cambio se aplica a la siguiente sin reiniciar la API. El motor financiero sigue sin depender de la base de datos.
- Las simulaciones ya guardadas no se recalculan, así que su reporte PDF y sus escenarios no cambian.
- Si faltara una fila, se usa el valor de referencia del código y se registra una advertencia. Si un valor guardado tiene otra forma (por ejemplo, un rango sin `bonus`), la petición falla: nunca se convierte en un bono de 0.
- **La TEA todavía no cambia las simulaciones.** La tabla la guarda y `GET /api/parameters` la devuelve, pero `POST /api/simulations` sigue exigiendo `annualEffectiveRate`. Para cumplir "lo utiliza en las nuevas simulaciones" (US09), los clientes tienen que leerla y enviarla, o el equipo tiene que aprobar que el campo sea opcional y tome este valor. Es un cambio de contrato y no se hizo.

## **5. GET /api/parameters**

No necesita token. Respuesta (las fechas son de ejemplo):

```json
{
  "annualEffectiveRate": 0.0885,
  "goodPayerBonusRanges": [
    { "minPrice": 0, "maxPrice": 200000, "bonus": 26400 },
    { "minPrice": 200000, "maxPrice": 300000, "bonus": 18200 },
    { "minPrice": 300000, "maxPrice": 400000, "bonus": 10000 }
  ],
  "effectiveFrom": {
    "annualEffectiveRate": "2026-11-28T03:28:55+00:00",
    "goodPayerBonusRanges": "2026-11-28T03:28:55+00:00"
  }
}
```

`effectiveFrom` es `null` solo si ese valor nunca se guardó. Está en `docs/api-contract/openapi.v0.yaml` y en Swagger.

## **6. What the PUT Endpoints Need**

1. Rutas bajo `/api/admin/parameters` con `[Authorize(Roles = Roles.Admin)]`.
2. Cambiar `value` y `effective_from` de la fila.
3. Antes de `SaveChangesAsync`, llamar a `ParameterChangeLog.Record(clave, valorAnterior, valorNuevo, idDelAdministrador)`, con las claves de `ParameterKeys` y los rangos como `GoodPayerBonusRange`. Así el cambio y su historial se guardan juntos.
4. Validar antes de guardar. US09 exige rechazar una TEA negativa o igual a cero. Para los rangos falta definir las reglas (por ejemplo, mínimo menor o igual que el máximo y rangos que no se crucen).
5. **Falta en US12:** su criterio pide el documento de respaldo de cada cambio, y `parameter_changes` no tiene dónde guardarlo (revisado en `develop`, `8542934`). Hay que acordarlo antes de hacer los `PUT`. La fuente del criterio es la copia revisada del capítulo III del informe.

## **7. Verification**

| Qué | Cómo |
|:--|:--|
| Pruebas automáticas | 341 pruebas de .NET (121 del motor, 119 de simulaciones y 101 de la API). Antes de este cambio eran 322. Las de la API usan la base en memoria de EF. |
| Mutaciones | 8 errores deliberados en una copia del repositorio; cada uno debía compilar y hacer fallar una prueba. En la primera ronda se detectaron 7. El que sobrevivió (la API perdía el precio mínimo guardado) mostró que faltaba probar un precio por debajo del rango; se agregó ese caso y ahora se detecta. |
| Migración | Creada con las mismas operaciones que usa `dotnet ef` (no estaba instalado). El modelo no tiene cambios pendientes. |
| PostgreSQL 17.5 local y temporal (2026-11-27) | Actualización de una base con 5 migraciones y 19 eventos de prueba (se conservaron) y creación de una base vacía. En ambas quedaron las 8 migraciones y las 2 filas, y `GET /api/parameters` respondió los valores iniciales. En la primera, además: el bono en los límites de cada rango, un cambio de la tabla aplicado sin reiniciar y el rechazo de una clave desconocida y de una fila repetida. |
| **No verificado** | La base de Render, PostgreSQL 16 (la versión del `docker-compose.yml` y de `render.yaml`) y los clientes (Landing, app y web). |
