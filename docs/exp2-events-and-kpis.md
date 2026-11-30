# **EXP2. Usage Events Export and KPIs**

Documento de la tarea EXP2 del Sprint 3-4: exportar los eventos de uso a CSV y calcular KPIs. Las herramientas están terminadas, configuradas con los nombres reales y probadas de extremo a extremo con una base local y eventos de prueba (sección 2.3); **faltan datos reales de uso validados**.

## **1. Status**

| Pieza | Estado al 2026-11-29 |
|:--|:--|
| Tabla `usage_events` y `POST /api/events` (TS09) | Hecho y desplegado en Render (PR #14). Columnas: `id`, `session_id`, `source`, `name`, `occurred_at`, `properties`. |
| Exportador a CSV (`tools/export_usage_events.py`) | Hecho. No supone ninguna columna: exporta las que tenga la tabla. |
| Calculador de KPI (`tools/compute_kpis.py`) | Hecho. Las columnas, los eventos y los KPI se definen en un archivo JSON. |
| Nombres reales de columnas y de eventos | Hecho: `tools/kpi_config.json` usa `name`, `occurred_at`, `session_id` y `source`, y los eventos que envían el Landing (TS10a) y el móvil (TS10b). |
| Lista de KPI | Definida por Franco López (autor de la tarea). Un compañero del equipo estuvo de acuerdo, el 2026-11-09, en que la defina él; no hay una aprobación por escrito (sección 3.2). |
| Eventos que los KPI necesitan | Confirmados: el Landing envía `page_viewed`, `simulation_started`, `simulation_completed`, `schedule_opened`, `language_changed` y `contact_message_sent`; el móvil envía `app_opened`, `simulation_started`, `simulation_completed`, `schedule_opened`, `scenario_saved`, `scenarios_compared`, `pdf_exported` y `lead_sent`. |
| Prueba con base local | Hecha el 2026-11-27 con eventos de prueba (sección 2.3). |
| Resultados | **Ninguno validado.** El 2026-11-29 se hizo una primera exportación de la base de Render. Este documento no incluye sus cifras porque falta saber qué eventos son pruebas del equipo. Las cifras de la sección 2.3 son de prueba. |

## **2. Export to CSV**

### **2.1. Usage**

Requiere Python 3.11 y `psycopg2` (`pip install psycopg2-binary`). La cadena de conexión va en la variable de entorno `DATABASE_URL` y no se acepta como argumento, para que no quede en el historial de la terminal.

```powershell
$env:DATABASE_URL = "postgresql://usuario:clave@host:5432/base"
python tools/export_usage_events.py --out events.csv
python tools/export_usage_events.py --out events.csv --time-column COLUMNA_FECHA --since 2026-11-07 --until 2026-11-11
```

| Opción | Qué hace |
|:--|:--|
| `--out` | Archivo de salida (por defecto `usage_events.csv`). No se sobrescribe un archivo existente salvo con `--force`. |
| `--table` | Tabla a exportar (por defecto `usage_events`; admite `esquema.tabla`). |
| `--time-column`, `--since`, `--until` | Filtran por una columna de fecha. `--since` incluye el límite y `--until` no. Una fecha sin zona se toma como hora de Lima (UTC-5). |
| `--order-by` | Columna para ordenar. |
| `--exclude-columns` | Columnas a omitir, separadas por comas. |

### **2.2. Safety Measures**

- **Solo lectura:** la conexión se abre en modo de solo lectura y la única sentencia es un `SELECT`. Los nombres de tabla y de columna se validan y se escriben como identificadores, no como texto libre.
- **Datos personales:** los eventos no deben tenerlos (requisito de TS09). Si alguna columna tiene un nombre que sugiere datos personales (`email`, `phone`, `dni`, `ip`, `user_id`, `buyer_id` y similares), el script avisa antes de escribir. Es solo un aviso sobre el nombre de la columna: no revisa el contenido. Con `--exclude-columns` se quitan del CSV.
- **Fórmulas en Excel:** el endpoint de eventos es público, así que cualquier texto de la tabla pudo ser escrito por un desconocido. Un texto que empiece por `=`, `+`, `-` o `@` se exporta con una comilla simple delante para que Excel no lo ejecute como fórmula. Los números negativos no se tocan.
- **Formato:** fechas en ISO 8601 con su zona, columnas JSON como JSON compacto y valores nulos como vacío. El archivo es UTF-8.

### **2.3. End-to-End Run With a Local Database (Test Data)**

> **Estos son datos de prueba, no resultados de EXP2.** Los eventos los generó un script y no vienen de ninguna persona. Estas cifras no van en la sección de resultados del informe.

Ejecutado el 2026-11-27 con el código de `develop` (`9a693e0`) y una base PostgreSQL 17.5 local, temporal y vacía, que solo escuchaba en `127.0.0.1`. La API aplicó sus 5 migraciones y `tools/send_local_test_events.py` envió 19 eventos de 6 sesiones por `POST /api/events`. El script solo acepta direcciones de esta computadora y marca cada sesión con `localtest-`. No puede saber qué base usa esa API: nunca hay que usarlo con una API local conectada a la base de Render.

| Sesión | Origen | Eventos enviados |
|:--|:--|:--|
| L1 | landing | vista, pausa de 3 s, inicio, completada, `contact_message_sent` |
| L2 | landing | vista, inicio (abandona) |
| L3 | landing | vista |
| M1 | mobile | apertura, inicio, pausa de 1 s, completada, `pdf_exported`, `lead_sent` |
| M2 | mobile | apertura, 1 inicio, pausa de 2 s, 3 completadas (como la app con "Nueva simulación") |
| M3 | mobile | apertura, inicio (abandona) |

Los conteos esperados se calcularon a mano a partir del escenario. La mediana esperada se calculó con las horas que devolvió el servidor.

| KPI | Total | landing | mobile | ¿Coincide? |
|:--|--:|--:|--:|:--|
| `sessions` | 6 | 3 | 3 | Sí |
| `sim_started` | 5 | 2 | 3 | Sí |
| `sim_completed` | 5 | 1 | 4 | Sí |
| `sessions_with_start` | 5 | 2 | 3 | Sí |
| `sessions_started_and_completed` | 3 | 1 | 2 | Sí |
| `completion_rate` | 60.0 % | 50.0 % | 66.7 % | Sí, con la definición nueva (sección 3.3) |
| `sessions_with_sim` | 3 | 1 | 2 | Sí |
| `sessions_with_contact` | 2 | 1 | 1 | Sí, después de la corrección |
| `contact_conversion` | 66.7 % | 100.0 % | 50.0 % | Sí, después de la corrección |
| `pdf_downloads` | 1 | 0 | 1 | Sí |
| `time_to_first_sim` | 2.0 s | 3.2 s | 1.5 s | Sí |

Las tres filas de la tasa de finalización (`sessions_with_start`, `sessions_started_and_completed` y `completion_rate`) se volvieron a calcular el 2026-11-29 con el mismo CSV. Con la definición anterior, `completion_rate` daba 100.0 %, 50.0 % y 133.3 %.

**Error corregido:** la configuración anterior solo contaba `contact_message_sent`, así que los contactos de la app (`lead_sent`) no se contaban. Con los mismos 19 eventos daba 1 sesión con contacto en total y 0 en el móvil ("0 de 2"). La app envía `lead_sent` solo cuando la API acepta el envío de la simulación a una inmobiliaria, con el consentimiento de contacto (`SendSimulationToAgencyUseCase`, `develop` móvil `7560f0f`).

**Exportación contra PostgreSQL real:** salieron las 19 filas, con `properties` (`jsonb`) como JSON compacto y las fechas con su zona. El filtro por el día de Lima de la prueba devolvió 19 filas; el de antes y el de después, 0. Sin `--force` no sobrescribió el archivo y `--exclude-columns properties` quitó la columna. En una conexión abierta con `connect_read_only`, PostgreSQL rechazó un `DELETE` (que además no afectaba ninguna fila) y un `CREATE TABLE` con `ReadOnlySqlTransaction`.

**Para repetirlo**, con una base local vacía (los valores en mayúsculas dependen de esa base). La API:

```powershell
$env:ConnectionStrings__HipoSimDb = "Host=127.0.0.1;Port=PUERTO;Database=BASE_DE_PRUEBA;Username=USUARIO;Password=CLAVE"
$env:ASPNETCORE_ENVIRONMENT = "Development"
dotnet run --project src/HipoSim.Api --no-launch-profile --urls http://127.0.0.1:5050
```

En otra terminal:

```powershell
python tools/send_local_test_events.py --url http://127.0.0.1:5050
$env:DATABASE_URL = "postgresql://USUARIO:CLAVE@127.0.0.1:PUERTO/BASE_DE_PRUEBA"
python tools/export_usage_events.py --out events_TEST.csv --time-column occurred_at --order-by occurred_at
python tools/compute_kpis.py --events events_TEST.csv --config tools/kpi_config.json --markdown kpis_TEST.md
```

La tabla de arriba vale para una tabla `usage_events` vacía; los tiempos varían un poco en cada ejecución. Los CSV no se suben al repositorio.

## **3. KPIs**

### **3.1. How the Calculator Works**

`tools/compute_kpis.py` lee el CSV y un archivo JSON de configuración. La configuración real es `tools/kpi_config.json`; `tools/kpi_config.example.json` es la plantilla, con marcadores en mayúsculas (`COLUMNA_NOMBRE_EVENTO`, `EVENTO_SIMULACION_COMPLETADA`...).

| Tipo de KPI | Qué calcula |
|:--|:--|
| `count` | Número de eventos con el nombre indicado (sin nombre, todos). |
| `sessions` | Sesiones distintas que tienen el evento indicado (sin evento, todas). |
| `ratio` | Un KPI dividido entre otro definido antes en la lista. Si el divisor es 0 muestra "sin datos". |
| `median_seconds_between` | Por sesión, segundos desde el primer evento `from` (por defecto, el primero de la sesión) hasta el primer evento `to`; la mediana de las sesiones que tienen ambos. Muestra cuántas sesiones se midieron. |

En `count` y `sessions`, `event` también admite una lista de nombres, para una misma acción que cada cliente llama distinto. Una sesión con más de uno de esos eventos se cuenta una sola vez en `sessions`.

`sessions` admite además `also_with` (junto con `event`): solo cuenta las sesiones que también tienen ese otro evento, sin importar el orden.

Si la configuración incluye una columna de origen (`source`, por ejemplo Landing o móvil), cada KPI se calcula también por cada origen. El resultado sale como tabla Markdown y, con `--out`, como CSV con el numerador y el denominador de cada razón.

```powershell
python tools/compute_kpis.py --events events.csv --config kpi_config.json --list-events
python tools/compute_kpis.py --events events.csv --config kpi_config.json --out kpis.csv --markdown kpis.md
```

`--list-events` muestra los nombres de evento que hay en el CSV con su cantidad, para completar la configuración sin adivinar. Si la configuración nombra un evento que no existe, el script avisa y muestra los que sí hay (así se detecta un error de escritura).

### **3.2. KPI List**

Lista definida por el autor de la tarea (Franco López). Un compañero del equipo estuvo de acuerdo, el 2026-11-09, en que la defina él; no existe una definición escrita del curso ni del equipo. Si se agrega, quita o cambia un KPI, se edita el JSON de configuración y se actualiza esta tabla. Los nombres de evento reales están en `tools/kpi_config.json`.

| Id | KPI | Qué mide | Cómo se calcula | Unidad |
|:--|:--|:--|:--|:--|
| `sessions` | Sesiones | Cuántas sesiones distintas generaron eventos. | `sessions` sin evento. | sesiones |
| `sim_started` | Simulaciones iniciadas | Cuántas veces alguien empezó una simulación. | `count` del evento de simulación iniciada. | eventos |
| `sim_completed` | Simulaciones completadas | Cuántas veces se llegó a un resultado. | `count` del evento de simulación completada. | eventos |
| `sessions_with_start` | Sesiones con simulación iniciada | Cuántas sesiones empezaron una simulación. | `sessions` con el evento de simulación iniciada. | sesiones |
| `sessions_started_and_completed` | Sesiones que iniciaron y completaron | De las que empezaron, cuántas obtuvieron un resultado. | `sessions` con el evento de simulación completada y `also_with` el de simulación iniciada. | sesiones |
| `completion_rate` | Tasa de finalización (por sesiones) | Qué parte de las sesiones que empiezan una simulación completa al menos una. | `ratio`: `sessions_started_and_completed` entre `sessions_with_start`. | % (con "n de m") |
| `sessions_with_sim` | Sesiones con simulación completada | Cuántas sesiones obtuvieron un resultado. | `sessions` con el evento de simulación completada. | sesiones |
| `sessions_with_contact` | Sesiones con contacto enviado | Cuántas sesiones enviaron un contacto. | `sessions` con `contact_message_sent` (Landing) o `lead_sent` (móvil). | sesiones |
| `contact_conversion` | Conversión a contacto | Qué parte de las sesiones con resultado llega a contactar a una inmobiliaria. | `ratio`: `sessions_with_contact` entre `sessions_with_sim`. | % (con "n de m") |
| `pdf_downloads` | Descargas de PDF | Uso del reporte PDF (TS03 y US08). | `count` del evento de descarga de PDF. | eventos |
| `time_to_first_sim` | Tiempo hasta la primera simulación | Qué tan rápido llega una sesión a un resultado. | `median_seconds_between`: del primer evento de la sesión al primer evento de simulación completada. | segundos (con "n sesiones medidas") |

Eran nueve KPI; `sessions_with_start` y `sessions_started_and_completed` se agregaron el 2026-11-29 como los conteos con los que se calcula `completion_rate`. Las mismas once filas están en `tools/kpi_config.json` (nombres reales) y en `tools/kpi_config.example.json` (marcadores). Un KPI cuyo evento no exista en los datos sale como 0 o "sin datos", nunca con un valor inventado.

**Lo que esta herramienta no calcula:** el uso del bono y de la gracia, si TS09 los guarda dentro de una columna JSON y no como eventos distintos, porque el calculador solo lee nombres de evento. Esos datos sí existen en las simulaciones guardadas por `POST /api/simulations`; si el equipo los quiere como KPI hay que consultarlos aparte.

### **3.3. How to Read the Results**

- **Definición de `completion_rate` (cambiada el 2026-11-29 por decisión de Franco López):** de las sesiones que iniciaron una simulación, cuántas completaron al menos una. No puede pasar del 100 %. La definición anterior dividía los eventos de simulación completada entre los de simulación iniciada. La app envía `simulation_started` una sola vez por formulario, y "Nueva simulación" vuelve al mismo formulario (`SimulationFormViewModel`, `develop` móvil `7560f0f`), así que quien simulaba tres veces generaba 1 inicio y 3 completadas. Por eso la tasa podía pasar del 100 % (también pasó en la primera exportación real) y tapar abandonos: en la prueba local el total daba 100.0 % ("5 de 5") aunque solo 3 de las 5 sesiones que empezaron llegaron a un resultado.
- **Límites de esta tasa:** mide sesiones, no cada simulación. Una sesión que abandona una simulación y completa otra cuenta como completada. Una sesión que completó sin tener un inicio en los datos (por ejemplo, porque el filtro de fechas lo dejó fuera) no entra en la tasa. `sim_started` y `sim_completed` son conteos de eventos y no se deben comparar entre sí. No se revisó cuándo envía estos eventos el Landing.
- La muestra son las personas de EXP1 (al menos 2 por integrante): serán pocas decenas de sesiones como máximo. Hay que informar los conteos junto al porcentaje ("2 de 3"), que es lo que ya muestra la tabla, y no generalizar a otros usuarios.
- Una persona que usa Landing y la app genera sesiones distintas; el calculador no las une.
- Los datos de quién probó, cuándo y qué hizo (EXP1) se anotan a mano y no salen de esta herramienta. Nunca se inventan.

### **3.4. Events and Fields the KPIs Need**

Para que la lista de la sección 3.2 se pueda calcular, los datos deben tener estos eventos y campos. Lo que falte aparece como 0 o "sin datos" y se informa así, sin reemplazarlo por otra cosa.

| Evento necesario | KPI que lo usan |
|:--|:--|
| Simulación iniciada | `sim_started`, `sessions_with_start`, `sessions_started_and_completed`, `completion_rate` |
| Simulación completada (se llegó al resultado) | `sim_completed`, `sessions_started_and_completed`, `completion_rate`, `sessions_with_sim`, `contact_conversion`, `time_to_first_sim` |
| Contacto enviado a una inmobiliaria | `sessions_with_contact`, `contact_conversion` |
| PDF descargado | `pdf_downloads` |

| Campo necesario en cada evento | KPI que lo usan |
|:--|:--|
| Nombre del evento | Todos |
| Identificador de sesión o de visitante anónimo | `sessions`, `sessions_with_start`, `sessions_started_and_completed`, `completion_rate`, `sessions_with_sim`, `sessions_with_contact`, `contact_conversion`, `time_to_first_sim` |
| Fecha y hora | `time_to_first_sim` y el filtro por la ventana de EXP1 |
| Origen (Landing o móvil) | Opcional: permite ver cada KPI por origen |

## **4. Questions for Gustavo (TS09)**

Preguntas escritas el 2026-11-09, antes de que TS09 llegara a `develop`. Las columnas y los nombres de evento ya están en la sección 1; se conservan como registro.

1. ¿Cómo se llama la tabla y cuáles son sus columnas y tipos? Necesito en concreto: nombre del evento, fecha y hora (¿con zona horaria?), identificador de sesión o de visitante anónimo, origen (Landing o móvil) y datos adicionales.
2. ¿Qué nombres de evento enviarán el Landing (TS10a) y el móvil (TS10b)? ¿Existen los cuatro eventos de la sección 3.4 (simulación iniciada, simulación completada, contacto enviado y PDF descargado)? Si alguno no existe, ¿se puede agregar antes del congelamiento?
3. ¿Cómo se identifica una sesión y cambia el identificador cada vez que se abre la aplicación?
4. ¿Hay alguna columna con datos personales? No debería haber ninguna.
5. ¿El `POST /api/events` ya está en Render y desde cuándo hay datos?
6. ¿Las opciones del bono y de la gracia se guardan como evento propio o dentro de un JSON?

## **5. What Remains**

1. Confirmar con el equipo qué eventos de la exportación del 2026-11-29 son pruebas, hechas a mano o con una herramienta. En esa exportación, el primer evento es del 14 de noviembre.
2. Fijar la ventana de datos reales. El plan decía EXP1, del 7 al 10 de noviembre, pero la migración que crea `usage_events` es del 12 de noviembre (`20261112051041_AddUsageEvents`): de esos días no hay eventos. La ventana tiene que cubrir sesiones de prueba hechas con la versión desplegada que ya envía eventos. También hay que confirmar con Carlos desde cuándo guarda datos la base de Render actual.
3. Exportar esa ventana de la base de Render (la cadena de conexión va solo en `DATABASE_URL`) y calcular los KPI.
4. Pegar la tabla y el CSV en el informe, junto con el registro manual de los probadores.

## **6. Verification**

| Qué | Cómo |
|:--|:--|
| Pruebas automáticas | 40 pruebas de `unittest` (`python -m unittest discover -s tools/tests -v`), con datos **sintéticos** escritos en el propio archivo de pruebas. Cubren el formato de cada tipo de valor, la protección contra fórmulas, el CSV con comas, comillas y saltos de línea, las opciones, los cuatro tipos de KPI, las listas de eventos, `also_with`, la configuración real para los contactos y para la tasa de finalización, los grupos, los errores de configuración y de CSV, la salida de la línea de comandos y que el script de prueba rechace direcciones remotas. |
| Mutaciones (2026-11-09) | 10 cambios deliberados y temporales en el código. En la primera ronda se detectaron 9; el décimo (el orden de los grupos) sobrevivió porque la prueba usaba solo 2 grupos, así que se agregó una prueba con 5 y ahora se detecta en 5 de 5 intentos. Después de cada cambio se restauró el original. |
| Mutaciones (2026-11-27) | 8 cambios en una copia de `tools`, sobre las listas de eventos, los contactos y el script de prueba. En la primera ronda se detectaron 7; el octavo (tomar la última simulación completada en vez de la primera) sobrevivió porque el reloj falso de la prueba no avanzaba entre envíos. Se corrigió la prueba y se detectan los 8. |
| Salida real (2026-11-09) | Se ejecutó la línea de comandos sobre un CSV sintético de 7 eventos y se revisó la tabla Markdown y el CSV; eso llevó a corregir los conteos que salían como `3.0` y el texto "1 sesiones". |
| Base local (2026-11-27) | API, `POST /api/events`, PostgreSQL 17.5, exportación y KPI de extremo a extremo con eventos de prueba (sección 2.3). |
| Mutaciones (2026-11-29) | 8 cambios en una copia de `tools`, sobre `also_with` y la configuración real de `completion_rate`; se detectan los 8. |
| Exportación real (2026-11-29) | Franco López ejecutó el exportador contra la base de Render y el calculador leyó el CSV. Al calcularlo de nuevo con la definición nueva de `completion_rate`, los demás KPI no cambiaron. |
| **No verificado** | Qué eventos reales son pruebas del equipo, y cuándo envían los eventos la Landing y la app en ejecución (en la prueba local los envió un script que los imita). |
