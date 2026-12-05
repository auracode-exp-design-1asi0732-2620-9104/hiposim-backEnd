# **BDD Scenarios and Static Analysis (Tasks 6.1 and 6.2)**

Documento de las tareas 6.1 y 6.2 del Sprint 3-4: escenarios BDD de las funciones nuevas (gracia, reporte PDF y parámetros de administración) y análisis estático de la solución. Las cifras de las secciones 2 y 3 se midieron el 2026-11-30 con el SDK de .NET 9.0.321. La medición anterior, del 2026-11-09 con el SDK 9.0.320, se conserva para comparar.

## **1. BDD Acceptance Scenarios**

### **1.1. Where They Live and What They Are**

Los escenarios están en `tests/acceptance/features/` y se escriben en español (Gherkin):

| Archivo | Contenido | Último cambio de estas tareas |
|:--|:--|:--|
| `parameters.feature` | Administración de parámetros: consulta, actualización de la TEA y de los rangos del bono, y previsualización (US09 a US11). | 2026-11-30: archivo nuevo, 13 escenarios (12 `@implemented` y 1 `@pending`). |
| `simulation.feature` | Simulación de crédito: éxito, validaciones, cronograma, indicadores, bono. | 2026-11-09: 4 escenarios de gracia (US03). |
| `report.feature` | Reporte PDF de una simulación (TS03). | 2026-11-09: archivo nuevo, 7 escenarios. |
| `leads.feature`, `registration.feature` | Conexión con inmobiliarias y registro. | Sin cambios. |

**Importante:** los archivos `.feature` no se ejecutan. El proyecto no usa Reqnroll ni SpecFlow, así que no existe un vínculo automático entre un escenario y una prueba. La etiqueta `@implemented` es una marca manual que significa "hay pruebas xUnit que verifican este comportamiento"; las tablas de las secciones 1.2 y 1.3 dicen cuáles. Si se cambia una prueba o se renombra, las tablas pueden quedar desactualizadas y hay que revisarlas a mano.

Las etiquetas `@US03-E1` y `@US03-E2` siguen la numeración de escenarios que ya usaba la trazabilidad de `engine-validation.md` (sección 2.6). En `parameters.feature`, las etiquetas `@US09-E1`, `@US09-E2`, `@US10-E1` y `@US11-E1` siguen los escenarios de aceptación de esas historias (épica EP04). Los escenarios sin número (por ejemplo `@US03`, `@TS03` o `@US11`) son casos adicionales que no vienen de un escenario del Jira. US12 no está en `parameters.feature` porque corresponde a otra tarea. `report.feature` no lleva etiqueta de épica porque no se confirmó cuál le corresponde.

### **1.2. Traceability of the Grace Period and Report Scenarios**

Los nombres de las pruebas son los del repositorio. Las pruebas `GetReport_*` sin otra clase indicada están en `SimulationReportEndpointTests`.

| Escenario | Pruebas que lo verifican |
|:--|:--|
| US03-E1, gracia parcial | `GracePeriodEndpointTests.Post_WhenPartialGraceOfThreeMonths_PaysOnlyInterestThenRecalculatesTheInstallmentFromMonthFour`, `BuildSchedule_WhenPartialGrace_...` en `AmortizationCalculatorTests`, ejemplo `partialGrace` del contrato. |
| US03-E2, gracia total | `GracePeriodEndpointTests.Post_WhenTotalGraceOfThreeMonths_RecordsNoPaymentsAndCapitalizesTheInterest` y `Post_WhenTotalGrace_EveryRegularInstallmentIsEqualAndTheLastOneIsNotAHugeBalloon`, `BuildSchedule_WhenTotalGrace_...` (desviación D5), ejemplo `totalGrace` del contrato. |
| US03, gracia inconsistente | `Post_WhenTheGraceIsInconsistent_Returns400KeyedByTheFieldAndStoresNothing` (5 casos: sin meses, sin tipo, tipo desconocido, meses negativos y gracia igual al plazo). |
| US03, gracia guardada | `Post_WhenGraceIsRequested_TheStoredSimulationKeepsTheGraceInputAndTheMarkedSchedule` (parcial y total). |
| TS03-200, sin cuenta | `GetReport_WhenTheSimulationWasCalculatedWithoutSigningIn_Returns200WithAPdf` y, en `SimulationReportServiceTests`, `GetReport_WhenTheSimulationHasNoBuyer_AnyCallerReceivesThePdf`. |
| TS03-200, simulación propia | `GetReport_WhenTheOwnerAsksForTheirSimulation_Returns200WithAPdf`, `GetReport_WhenTheCallerIsTheOwner_ReturnsThePdf` y la prueba de extremo a extremo `Simulation_report_is_read_back_from_the_database_and_only_its_owner_can_download_it` (`HipoSim.Api.Tests`). |
| TS03-403, otro Comprador | `GetReport_WhenAnotherBuyerAsks_Returns403AsProblemJson` y, en el servicio, `GetReport_WhenTheSimulationBelongsToABuyerAndTheCallerIsNotThatBuyer_ReturnsForbidden`. |
| TS03-403, sin sesión | `GetReport_WhenNobodyIsSignedInAndTheSimulationBelongsToABuyer_Returns403`. |
| TS03-404, inexistente | `GetReport_WhenTheIdDoesNotExist_Returns404AsProblemJson` y, en el servicio, `GetReport_WhenTheIdIsUnknown_ReturnsNotFoundWithoutGeneratingAnything`. |
| TS03-404, formato inválido | `GetReport_WhenTheIdIsNotAGuid_Returns404`. |
| TS03, contenido del reporte | `SimulationReportContentBuilderTests` (16), `QuestPdfSimulationReportGeneratorTests` (5, incluidas las páginas con 60 y 240 cuotas), `GetReport_WhenTheSimulationHasGraceAndInsurance_Returns200` y 3 pruebas del PDF en `ContractConformanceTests`. |

Los escenarios anteriores de `simulation.feature` (US01, US02, US04, US05 y TS06) ya estaban trazados en la sección 2.6 de `engine-validation.md` y no se tocaron. Los escenarios de `leads.feature` y `registration.feature` pertenecen a otras tareas y no se revisaron aquí, por lo que su etiqueta `@implemented` no está comprobada por este documento.

### **1.3. Traceability of the Admin Parameter Scenarios**

Las pruebas de `parameters.feature` están en `HipoSim.Api.Tests` (`ParametersEndpointTests`, `ParameterUpdatesTests` y `ParameterPreviewTests`) y en `HipoSim.Simulations.Tests` (`SimulationServiceTests`).

| Escenario | Pruebas que lo verifican |
|:--|:--|
| US09 y US10, consulta de los parámetros vigentes | `ParametersEndpointTests.Without_stored_rows_the_reference_values_are_returned_without_a_date` y `The_stored_values_are_returned_with_the_date_since_which_they_apply`. |
| US09-E1, actualización de la TEA | `ParameterUpdatesTests.A_valid_rate_is_saved_with_its_effective_date_and_its_history_entry` y `A_rate_of_one_is_the_highest_accepted_and_a_missing_row_is_created`. |
| US09-E1, uso de la TEA en las nuevas simulaciones (`@pending`) | Ninguna: no está implementado. `POST /api/simulations` exige `annualEffectiveRate` en la solicitud y calcula con ese valor. |
| US09-E2, TEA negativa o igual a cero | `ParameterUpdatesTests.An_invalid_rate_update_is_rejected_and_the_current_rate_is_kept` (casos 0 y -0.05). |
| US09, otros datos no válidos | La prueba anterior (8 casos en total) y `ParameterUpdatesTests.A_supporting_document_longer_than_300_characters_is_rejected`. |
| US10-E1, nuevos rangos y montos | `ParameterUpdatesTests.New_ranges_are_saved_sorted_with_history_and_the_next_simulation_uses_them`, `ParametersEndpointTests.A_new_simulation_applies_the_ranges_stored_in_admin_parameters_without_a_restart` y `SimulationServiceTests.CalculateAsync_ReadsTheBonusTableOnEverySimulation`. |
| US10, tabla no válida | `ParameterUpdatesTests.Invalid_ranges_are_rejected_and_the_current_table_is_kept` (16 casos) y `Ten_ranges_are_accepted_and_ranges_without_a_supporting_document_are_not`. |
| US11-E1, previsualización de la TEA | `ParameterPreviewTests.A_new_rate_shows_the_current_and_the_new_installment_of_the_standard_simulation`, `A_preview_saves_no_parameter_history_or_simulation` y `SimulationServiceTests.Preview_WithTheTableInForce_GivesTheFiguresOfCalculateAsyncAndSavesNothing`. |
| US11, previsualización de rangos | `ParameterPreviewTests.New_ranges_change_the_bonus_and_keep_the_rate_in_force`, `The_rate_and_the_ranges_can_be_previewed_together` y `A_standard_price_outside_every_proposed_range_gets_no_bonus`. |
| US11, coincide después de publicar | `ParameterPreviewTests.What_the_preview_shows_is_what_the_simulation_gives_after_publishing`. |
| US11, valor que no se podría guardar | `ParameterPreviewTests.A_value_that_could_not_be_saved_cannot_be_previewed` (11 casos). |
| US11, sin monto por financiar | `ParameterPreviewTests.A_mistyped_bonus_that_leaves_nothing_to_finance_is_shown_without_an_installment` y `SimulationServiceTests.Preview_WhenDownPaymentAndBonusLeaveNothingToFinance_HasNoAmounts`. |
| US09 a US11, solo el Administrador | `ParameterUpdatesTests.Only_the_administrator_can_update_a_parameter` y `An_administrator_token_of_an_account_that_is_not_an_administrator_cannot_save`; `ParameterPreviewTests.Only_the_administrator_can_preview` y `An_administrator_token_of_an_account_that_is_not_an_administrator_cannot_preview`. |

## **2. Static Analysis**

### **2.1. What Was Analyzed**

El análisis del 2026-11-30 se hizo sobre una exportación limpia (`git archive`) de `origin/develop` en el commit `f1a65a0`, que ya incluye los cambios de US09 a US11. Se analizaron los siete proyectos de la solución: motor, simulaciones, API, el prototipo y los tres proyectos de pruebas.

La medición del 2026-11-09 se hizo sobre una copia temporal que juntaba `origin/develop` (`8dde64e`) con las ramas de US03 y TS03, que entonces tenían Pull Requests abiertos.

### **2.2. Tools and Commands**

| Herramienta | Comando | Qué revisa |
|:--|:--|:--|
| Compilador con analizadores por defecto | `dotnet build HipoSim.FinancialEngine.sln` | Advertencias del compilador y reglas activas por defecto. |
| Analizadores de .NET en modo Recommended | `dotnet build HipoSim.FinancialEngine.sln --no-incremental -p:AnalysisMode=Recommended -p:EnableNETAnalyzers=true` | Reglas de calidad CA (diseño, rendimiento, globalización). |
| `dotnet format` | `dotnet format HipoSim.FinancialEngine.sln --verify-no-changes --no-restore --severity info --report <carpeta>` | Espacios en blanco, estilo (IDE) y analizadores a nivel `info`. Termina con código 2 si algo no cumple. |
| Paquetes vulnerables | `dotnet list HipoSim.FinancialEngine.sln package --vulnerable --include-transitive` | Vulnerabilidades conocidas en paquetes directos y transitivos. |
| Paquetes en desuso | `dotnet list HipoSim.FinancialEngine.sln package --deprecated` | Paquetes marcados como obsoletos. |

No existe un archivo `.editorconfig` ni un `Directory.Build.props` en el repositorio, por lo que todas las reglas son las de por defecto de cada herramienta.

### **2.3. Results**

| Revisión | 2026-11-09 | 2026-11-30 |
|:--|:--|:--|
| Compilación por defecto | 0 advertencias y 0 errores. | 0 advertencias y 0 errores. |
| Analizadores Recommended | 179 advertencias y 0 errores. | 258 advertencias y 0 errores. |
| `dotnet format` | 651 hallazgos: 621 de espacio en blanco y 30 sugerencias `info`. | 691 hallazgos: 646 de espacio en blanco y 45 sugerencias `info` (código de salida 2). |
| Paquetes vulnerables | Ninguno. | Ninguno, en los siete proyectos, incluidos los transitivos (incluye QuestPDF 2026.9.1). |
| Paquetes en desuso | Solo `xunit 2.9.2` (`Legacy`). | Solo `xunit 2.9.2`, marcado como `Legacy` (sucesor: `xunit.v3`), en los tres proyectos de pruebas. |

**Analizadores Recommended:**

| Regla | 11-09 | 11-30 | Dónde (11-30) | Qué dice |
|:--|--:|--:|:--|:--|
| CA1707 | 166 | 241 | Proyectos de pruebas | Guiones bajos en nombres de miembros. |
| CA1305 | 7 | 7 | `PythonParityTests` (2), `ContractConformanceTests` (5) | Conversión de texto sin indicar la cultura. |
| CA1861 | 0 | 3 | Migraciones `AddUsageEvents`, `AddScenarios` y `AddParameterChanges` | Un arreglo constante pasado como argumento. |
| CA1822 | 2 | 2 | `QuestPdfSimulationReportGenerator.Compose`, `SimulationRequestValidator.Validate` | Miembro que podría ser `static`. |
| CA1859 | 2 | 2 | `AuthController`, `SimulationsController` | El método privado podría devolver `ActionResult` en vez de `IActionResult`. |
| CA1869 | 1 | 1 | `PythonParityTests` | Se crea un `JsonSerializerOptions` nuevo en vez de reutilizar uno. |
| CA1848 | 0 | 1 | `AdminParameterStore` | Sugiere delegados `LoggerMessage` para registrar mensajes. |
| CA1050 | 1 | 1 | `Program.cs` | Tipo declarado fuera de un espacio de nombres. |
| **Total** | **179** | **258** | | |

**`dotnet format` del 2026-11-30 (691 hallazgos en 34 archivos distintos):**

| Tipo | Cantidad | Dónde |
|:--|--:|:--|
| Espacio en blanco | 646 | En `HipoSim.Api.Tests`: `LeadsEndpointTest.cs` (544), `ApiHttpTests.cs` (19), `ParameterUpdatesTests.cs` (12), `ParameterPreviewTests.cs` (9), `AuthTests.cs` (5) y `ParametersEndpointTests.cs` (4). En `HipoSim.Api`: `HipoSimDbContext.cs` (46), `LeadsController.cs` (3), `LeadService.cs` (3) y `LeadContracts.cs` (1). |
| Sugerencias de estilo `info` | 45 | IDE0305 (21), IDE0028 (4), IDE0300 (4), IDE0042 (3), CA1861 (3), IDE0290 (2), CA1822 (2), CA1859 (2) y una de CA1869, xUnit1044, SYSLIB1045 y CA1050. |

Ningún hallazgo de espacio en blanco está en el motor financiero, en `HipoSim.Simulations` ni en sus proyectos de pruebas. Todos están en `HipoSim.Api` y `HipoSim.Api.Tests`.

**Hallazgos nuevos desde el 2026-11-09.** Se identificaron comparando los conteos por regla y, en las sugerencias `info`, la fecha de cada línea con `git blame`.

| Origen | Recommended | Espacio en blanco | Sugerencias `info` |
|:--|--:|--:|--:|
| Pruebas nuevas, solo CA1707 | 75 | 0 | 0 |
| Código y pruebas de los parámetros de administración (US09 a US11) | 1 | 25 | 7 |
| Migraciones de Entity Framework Core | 3 | 0 | 6 |
| Historial de parámetros y configuración de Swagger | 0 | 0 | 2 |
| **Total de nuevos** | **79** | **25** | **15** |

La fila de CA1707 reúne todas las pruebas nuevas de la solución, incluidas las de los parámetros de administración.

### **2.4. Interpretation and Decisions**

| Hallazgo | Decisión | Motivo |
|:--|:--|:--|
| CA1707 (241) | Aceptado, no se cambia. | Las pruebas usan nombres descriptivos separados con guiones bajos, ya sea `Metodo_Cuando_Resultado` o una frase. Si se activan los analizadores en el CI, conviene silenciar esta regla solo para `tests/**`. |
| CA1305 (7) | Pendiente, riesgo bajo. | Son pruebas que convierten números a texto. Pasan hoy; el riesgo es que cambien en un equipo con otra configuración regional. Se corrige con `CultureInfo.InvariantCulture`. Al 2026-11-30 sigue sin corregirse. |
| CA1861 (3) | Aceptado, no se cambia. | Está en migraciones generadas por Entity Framework Core y el arreglo se usa solo al aplicar la migración. |
| CA1848 (1) | Aceptado, no se cambia. | Es una sugerencia de rendimiento. Ese mensaje solo se escribe cuando falta una fila en `admin_parameters`. |
| CA1822, CA1859, CA1869, CA1050 | Aceptado, no se cambia. | Son sugerencias de rendimiento o de estilo sin efecto funcional. `Program` debe seguir visible para `WebApplicationFactory<Program>`. |
| Espacio en blanco en `HipoSim.Api` y `HipoSim.Api.Tests` (646) | Pendiente. No se toca en este cambio, que solo es de documentación. | Se corrige con `dotnet format whitespace`, que no cambia el comportamiento. 25 de estos hallazgos están en las tres clases de pruebas de los parámetros de administración. |
| Sugerencias `info` (45) | Aceptadas, no se cambian. | Son sugerencias de estilo, modernización o rendimiento. |
| `xunit` en desuso | Aceptado, no se cambia. | Migrar a `xunit.v3` cambia el modelo de las pruebas y no cabe antes del congelamiento. |
| Paquetes vulnerables | Sin acción. | Ninguno encontrado. |

### **2.5. Limitations**

- Es un análisis de un solo momento, sobre la copia descrita en 2.1. La sección 2.2 es el procedimiento para repetirlo.
- Estas revisiones no se ejecutan en el CI. Al 2026-11-30, en `develop` no hay un flujo de CI para la API (en `.github/workflows/` solo está `monitoring.yml`). La rama `feature/tf-api-devops`, todavía sin integrar, propone uno que compila y ejecuta las pruebas, sin estas revisiones.
- No se ejecutó ninguna herramienta de análisis de seguridad de código (por ejemplo CodeQL o SonarCloud), solo las de la sección 2.2.
- Las reglas son las de por defecto. Un `.editorconfig` del equipo cambiaría los resultados.
- Entre las dos mediciones el SDK pasó de 9.0.320 a 9.0.321.
- La copia del 2026-11-30 se analizó con finales de línea CRLF, como en una copia de trabajo de Windows con `core.autocrlf=true`. Con otros finales de línea el conteo de `dotnet format` puede cambiar.
- El `dotnet list package --vulnerable` consulta nuget.org en el momento de ejecutarlo; los resultados pueden cambiar con el tiempo.

## **3. Test Counts**

Resultado de `dotnet test HipoSim.FinancialEngine.sln` en cada medición. La columna del 2026-11-09 corresponde a la integración descrita en 2.1.

| Proyecto | 2026-11-09 | 2026-11-30 | Con error (11-30) |
|:--|--:|--:|--:|
| `HipoSim.FinancialEngine.Tests` | 109 | 121 | 0 |
| `HipoSim.Simulations.Tests` | 118 | 123 | 0 |
| `HipoSim.Api.Tests` | 56 | 187 | 0 |
| **Total** | **283** | **431** | **0** |

De las 187 pruebas de la API, 83 son de las tres clases de parámetros de administración: `ParametersEndpointTests` (6), `ParameterUpdatesTests` (45) y `ParameterPreviewTests` (32).

Además, el 2026-11-30 `python -m unittest discover -s tools/tests` ejecutó 40 pruebas de las herramientas en Python, todas correctas.

Este cambio no actualiza las cifras de `engine-validation.md`, que corresponden a las fechas en que se midieron.

## **4. How to Reproduce**

```bash
# Build and tests
dotnet build HipoSim.FinancialEngine.sln
dotnet test HipoSim.FinancialEngine.sln
python -m unittest discover -s tools/tests

# Analyzers in Recommended mode
dotnet build HipoSim.FinancialEngine.sln --no-incremental -p:AnalysisMode=Recommended -p:EnableNETAnalyzers=true

# Format check (exit code 2 means there are findings)
dotnet format HipoSim.FinancialEngine.sln --verify-no-changes --no-restore --severity info

# Packages
dotnet list HipoSim.FinancialEngine.sln package --vulnerable --include-transitive
dotnet list HipoSim.FinancialEngine.sln package --deprecated
```
