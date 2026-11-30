# **Admin Parameters (US09 and US10)**

Documento de las tareas del backend sobre los parámetros: la tabla `admin_parameters`, con el motor leyendo de ella, `GET /api/parameters`, los `PUT` con los que el administrador guarda la TEA y los rangos, y la vista previa de un cambio.

## **1. Status**

| Pieza | Estado al 2026-11-29 |
|:--|:--|
| Tabla `admin_parameters` y su migración (`20261128032855_AddAdminParameters`) | Hecho. |
| La simulación lee de la tabla los rangos del Bono del Buen Pagador | Hecho. |
| `GET /api/parameters` (público) | Hecho. |
| `PUT` de la tasa (US09) y de los rangos (US10) | Hecho (sección 6). US09 sigue incompleta: la TEA guardada todavía no cambia las simulaciones (sección 4). |
| Vista previa antes de publicar (US11) | Hecho (sección 7). |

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

## **6. Saving a Parameter (PUT)**

Solo el administrador: sin token la API responde 401 y a un comprador o un asesor, 403. También responde 401 si la cuenta del token ya no existe o ya no es de administrador. Las rutas siguen la forma `PUT /api/admin/parameters/{key}` del capítulo V del informe (en la copia revisada), con las mismas claves de la tabla y del historial.

| Ruta | Cuerpo (valores de ejemplo) |
|:--|:--|
| `PUT /api/admin/parameters/annualEffectiveRate` | `{ "annualEffectiveRate": 0.09, "supportingDocument": "RM N° 001-2026-VIVIENDA" }` |
| `PUT /api/admin/parameters/goodPayerBonusRanges` | `{ "goodPayerBonusRanges": [ { "minPrice": 0, "maxPrice": 200000, "bonus": 26400 } ], "supportingDocument": "RM N° 001-2026-VIVIENDA" }` |

La respuesta 200 es la misma de `GET /api/parameters`.

### **6.1. Validation Rules**

US09 solo exige rechazar una TEA negativa o igual a cero, y US10 no define reglas para los rangos. Las demás son una propuesta del autor de la tarea, para que el equipo la confirme.

| Dato | Regla |
|:--|:--|
| TEA | Mayor que 0 y como máximo 1, la misma regla de `POST /api/simulations`. Así se rechaza un 8.85 escrito como porcentaje. |
| `supportingDocument` | Obligatorio, de 3 a 300 caracteres (regla del historial de US12). |
| Cantidad de rangos | De 1 a 10. Se envía la tabla completa, que reemplaza a la anterior. Una lista vacía se rechaza porque quitaría el bono de todas las simulaciones nuevas. |
| Cada rango | `minPrice` de 0 o más, `maxPrice` mayor que `minPrice`, y `bonus` mayor que 0 y menor que `maxPrice`. |
| Entre rangos | No se cruzan. Dos pueden compartir un precio límite, que toma el rango menor. Puede haber huecos, que quedan sin bono. Se guardan ordenados por `minPrice`. |

Una petición que incumple una regla recibe 400 con el error en su campo (por ejemplo, `goodPayerBonusRanges[1].bonus`) y no cambia nada.

### **6.2. How a Change Is Saved**

- El valor nuevo, `effective_from` y la entrada del historial (`ParameterChangeLog.Record`) se guardan en el mismo `SaveChangesAsync`, es decir, en una sola transacción. `effective_from` es igual al `changedAt` del historial.
- El cambio rige desde que se guarda. No se puede programar para una fecha futura.
- Si el valor guardado tenía una forma incorrecta, un `PUT` válido lo repara y el historial conserva el texto anterior.

### **6.3. Known Limits**

- La TEA guardada todavía no cambia las simulaciones (sección 4).
- No hay control de concurrencia: si dos cambios del mismo parámetro llegan a la vez, el historial podría mostrar el mismo valor anterior en ambos.
- Swagger no marca que las rutas de `/api/admin` usan token (el filtro solo lo marca en simulaciones y leads), así que Swagger UI no lo envía al probarlas. Esas rutas en Swagger y Postman son una tarea de otro integrante.

## **7. Preview Before Publishing (US11)**

`POST /api/admin/parameters/preview`, solo para el administrador, con las mismas respuestas 401 y 403 de los `PUT`. La ruta es la de la tarea del sprint. El capítulo V del informe (en la copia revisada) la escribe como `POST /api/admin/parameters/{key}/preview`, así que hay que actualizarlo.

Calcula dos veces una **simulación estándar**: con los valores vigentes y con los de la petición. US11 no define esa simulación; esta es una propuesta del autor de la tarea, para que el equipo la confirme.

| Dato | Valor |
|:--|:--|
| Precio de la vivienda | S/ 280,000 |
| Cuota inicial | S/ 42,000 |
| Plazo | 240 meses |
| Periodo de gracia | Ninguno |
| Bono del Buen Pagador | Solicitado |

Se envía `annualEffectiveRate`, `goodPayerBonusRanges` o ambos, con las reglas de la sección 6.1 y sin `supportingDocument`. El que no se envía conserva el valor vigente. Ejemplo de petición: `{ "annualEffectiveRate": 0.09 }`. Respuesta con los valores iniciales:

```json
{
  "standardSimulation": { "propertyPrice": 280000, "downPayment": 42000, "termInMonths": 240, "applyGoodPayerBonus": true },
  "current": { "annualEffectiveRate": 0.0885, "goodPayerBonus": 18200, "financedAmount": 219800, "monthlyInstallment": 1908.88 },
  "proposed": { "annualEffectiveRate": 0.09, "goodPayerBonus": 18200, "financedAmount": 219800, "monthlyInstallment": 1928.22 }
}
```

- **No guarda nada:** ni parámetros, ni historial, ni simulaciones.
- Usa el mismo cálculo de `POST /api/simulations`, separado del guardado (`SimulationService.Preview`). `monthlyInstallment` es capital más interés, sin seguros.
- `current` usa la TEA publicada. La simulación de un cliente solo coincide si el cliente envía esa misma TEA (sección 4).
- Si la cuota inicial y el bono cubren todo el precio, `financedAmount` y `monthlyInstallment` son `null`. Suele indicar un monto mal escrito, como 264000 en vez de 26400. Si un valor así ya se publicó, `current` sale en `null` y aun así se puede ver la corrección en `proposed`.
- **Límite:** solo muestra el efecto sobre S/ 280,000. Un cambio en un rango que no incluye ese precio no altera la cuota.
- **Por confirmar:** las reglas de la sección 6.1 aceptan ese 264000 en un rango de hasta 400000, porque es menor que `maxPrice`. La vista previa lo muestra, pero el `PUT` no lo bloquea.

## **8. Verification**

| Qué | Cómo |
|:--|:--|
| Pruebas automáticas (2026-11-29) | 426 pruebas de .NET (121 del motor, 123 de simulaciones y 182 de la API), con los cambios de `develop` hasta `70592ca`; 36 son de la vista previa y 45 de los `PUT`. Al terminar la tabla y el `GET` (2026-11-27) eran 341, y antes de ellos, 322. Las de la API usan la base en memoria de EF. |
| Mutaciones | 8 errores deliberados en una copia del repositorio; cada uno debía compilar y hacer fallar una prueba. En la primera ronda se detectaron 7. El que sobrevivió (la API perdía el precio mínimo guardado) mostró que faltaba probar un precio por debajo del rango; se agregó ese caso y ahora se detecta. |
| Migración | Creada con las mismas operaciones que usa `dotnet ef` (no estaba instalado). El modelo no tiene cambios pendientes. |
| PostgreSQL 17.5 local y temporal (2026-11-27) | Actualización de una base con 5 migraciones y 19 eventos de prueba (se conservaron) y creación de una base vacía. En ambas quedaron las 8 migraciones y las 2 filas, y `GET /api/parameters` respondió los valores iniciales. En la primera, además: el bono en los límites de cada rango, un cambio de la tabla aplicado sin reiniciar y el rechazo de una clave desconocida y de una fila repetida. |
| Mutaciones de los `PUT` (2026-11-29) | 16 errores deliberados en una copia del repositorio, sobre las reglas, los permisos y el guardado; cada uno debía compilar y hacer fallar una prueba. Se detectan los 16. Los `PUT` no cambian el modelo de la base, así que no tienen migración. |
| PostgreSQL 17.5 local y temporal (2026-11-29) | En una base vacía se aplicaron las 9 migraciones. Con un administrador de prueba: sin token 401 y comprador 403; una TEA negativa y dos rangos cruzados, 400 sin cambios; los dos `PUT` válidos, uno con un documento de 300 caracteres, 200. La simulación siguiente usó los rangos nuevos. El historial guardó el valor anterior, el nuevo, el autor y el documento, con la misma fecha que el parámetro. |
| Mutaciones de la vista previa (2026-11-29) | 19 errores deliberados en una copia del repositorio, sobre el cálculo, las reglas, los permisos y que no se guarde nada. Se detectan los 19. La vista previa no cambia el modelo de la base. |
| PostgreSQL 17.5 local y temporal, vista previa (2026-11-29) | En una base vacía con las 9 migraciones. Sin token 401 y comprador 403; las dos cuotas del ejemplo de la sección 7; una TEA negativa y una petición vacía, 400; el monto mal escrito, sin cuota. Después de las vistas previas, los parámetros seguían igual y no había historial ni simulaciones. Al publicar la tabla probada, la simulación siguiente dio la misma cuota. |
| **No verificado** | La base de Render, PostgreSQL 18 (la versión de `render.yaml`) y los clientes (Landing, app y web). |
