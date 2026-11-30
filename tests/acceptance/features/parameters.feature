# language: es
@EP04
Característica: Administración de parámetros del simulador
  Como Administrador
  Quiero actualizar y previsualizar la TEA de referencia y los rangos del Bono del Buen Pagador
  Para mantener vigentes los valores del simulador sin publicar un cambio por error

  @US09 @US10 @implemented
  Escenario: Consulta de los parámetros vigentes
    Dado que la persona que consulta no ha iniciado sesión
    Cuando solicita los parámetros vigentes
    Entonces el sistema responde con código 200
    Y muestra la TEA de referencia, los rangos del bono y la fecha desde la que rige cada valor guardado

  @US09-E1 @implemented
  Escenario: Actualización de la TEA de referencia
    Dado que el Administrador ingresa una TEA válida de 0.09 y su documento de respaldo
    Cuando confirma la actualización
    Entonces el sistema responde con código 200
    Y guarda el nuevo valor con su fecha de vigencia
    Y registra en el historial el valor anterior, el valor nuevo, quién lo cambió y el documento de respaldo

  # Pendiente: POST /api/simulations calcula con la TEA que envía el cliente, no con la guardada.
  @US09-E1 @pending
  Escenario: Uso de la TEA guardada en las nuevas simulaciones
    Dado que el Administrador actualizó la TEA de referencia
    Cuando se solicita una nueva simulación
    Entonces el sistema la calcula con la TEA guardada

  @US09-E2 @implemented
  Escenario: TEA negativa o igual a cero
    Dado que el Administrador ingresa una TEA negativa o igual a cero
    Cuando intenta confirmar la actualización
    Entonces el sistema responde con código 400
    Y mantiene la TEA vigente
    Y no agrega ninguna entrada al historial

  @US09 @implemented
  Escenario: Actualización de TEA con datos no válidos
    Dado que el Administrador envía una TEA mayor que 1, no envía la TEA, o envía un documento de respaldo ausente, de menos de 3 caracteres o de más de 300
    Cuando intenta confirmar la actualización
    Entonces el sistema responde con código 400
    Y no guarda el cambio

  @US10-E1 @implemented
  Escenario: Nuevos rangos y montos del bono
    Dado que la normativa cambia
    Cuando el Administrador ajusta los rangos de precio mínimo y máximo y los montos del bono
    Entonces el sistema responde con código 200
    Y guarda la tabla ordenada por precio, con su fecha de vigencia y su entrada en el historial
    Y las siguientes simulaciones evalúan la elegibilidad con los nuevos tramos, sin reiniciar la API

  @US10 @implemented
  Escenario: Tabla de rangos no válida
    Dado que el Administrador envía una tabla vacía, con más de 10 rangos, con rangos que se cruzan, o con un precio mínimo, un precio máximo o un bono no válido
    Cuando intenta confirmar la actualización
    Entonces el sistema responde con código 400
    Y señala el campo con error
    Y mantiene la tabla vigente

  @US11-E1 @implemented
  Escenario: Previsualización del impacto de un cambio de TEA
    Dado que la TEA vigente es 0.0885
    Y que el Administrador propone una TEA de 0.09
    Cuando solicita una previsualización
    Entonces el sistema muestra la cuota anterior de 1908.88 y la cuota nueva de 1928.22 de la simulación estándar
    # Simulación estándar: vivienda de 280000, cuota inicial de 42000, 240 meses y con bono.
    Y no publica el cambio ni guarda historial ni simulaciones

  @US11 @implemented
  Escenario: Previsualización de nuevos rangos del bono
    Dado que el Administrador propone una tabla de rangos, sola o junto con una TEA nueva
    Cuando solicita una previsualización
    Entonces el sistema compara el bono, el monto financiado y la cuota de la simulación estándar, antes y después del cambio

  @US11 @implemented
  Escenario: La previsualización coincide con el resultado después de publicar
    Dado que el Administrador previsualizó una TEA y una tabla de rangos nuevas
    Y que luego publica ambos valores
    Cuando se solicita la simulación estándar con la TEA publicada
    Entonces el monto financiado y la cuota son los que mostró la previsualización

  @US11 @implemented
  Escenario: Previsualización de un valor que no se podría guardar
    Dado que el Administrador no envía ningún valor, o envía uno que la actualización rechazaría
    Cuando solicita una previsualización
    Entonces el sistema responde con código 400
    Y señala los campos con error

  @US11 @implemented
  Escenario: Un bono propuesto deja la simulación estándar sin monto por financiar
    Dado que el Administrador propone por error un bono de 264000 para viviendas de hasta 400000
    Cuando solicita una previsualización
    Entonces el sistema muestra el bono propuesto sin monto financiado ni cuota

  @US09 @US10 @US11 @implemented
  Escenario: Solo el Administrador cambia o previsualiza los parámetros
    Dado que quien llama no ha iniciado sesión, tiene el rol de Comprador o de Asesor, o usa un token de administrador de una cuenta que ya no lo es
    Cuando intenta actualizar o previsualizar un parámetro
    Entonces el sistema responde con código 401 sin sesión, 403 al Comprador y al Asesor, y 401 a la cuenta que ya no es administradora
    Y no guarda ningún cambio
