# UltraLowLatency.Client - Program.cs

## Propósito
Cliente TCP que conecta a `127.0.0.1:5055`, envía mensajes fijos de 32 bytes y mide el RTT (round-trip time) en nanosegundos usando `Stopwatch.GetTimestamp()`. Realiza un warm-up y luego una cantidad configurable de iteraciones medidas, guardando resultados en CSV y un resumen estadístico.

## Contrato
- Entrada: servidor escuchando en `Host:Port` y aceptando mensajes de `MessageSize` bytes.
- Salida: archivos en `logs/`: `latencies_{ts}.csv` (lista de RTT por iteración en ns) y `summary_{ts}.txt` con estadísticas (min, p50, p90, p95, p99, max, mean).
- Errores: excepciones de socket o I/O; falta de permisos para prioridad (silencioso en catch).

## Parámetros principales
- `Host = "127.0.0.1"`
- `Port = 5055`
- `MessageSize = 32`
- `WarmupIters = 5_000`
- `MeasureIters = 100_000`
- `PinProcessHighPriority = true`
- `OutDir = "logs"`

## Explicación por bloques

1) Prioridad de proceso / hilo
- Igual que en el servidor, se intenta elevar la prioridad del proceso y del hilo para reducir probabilidad de preemption y, por ende, jitter.

2) Preparación de directorio y nombres de salida
- `Directory.CreateDirectory(OutDir)` y creación de rutas `csvPath` y `summaryPath` con timestamp para resultados reproducibles.

3) Conexión y opciones del socket
- `NoDelay = true` para desactivar Nagle.
- `ReceiveBufferSize` y `SendBufferSize` ajustados a `MessageSize`.
- Conexión persistente, evitando overhead de reconexión por iteración.

4) Prealocación de buffers y mensaje fijo
- `sendBuf` y `recvBuf` creados antes de las pruebas y `sendBuf` llenado con un patrón constante para evitar variaciones.
- Evita allocations durante el bucle de medición y reduce la presión sobre GC.

5) Timestamp helper
- `TicksToNanoseconds(long ticks)` convierte ticks de `Stopwatch` a nanosegundos: `ns = ticks * 1_000_000_000 / Stopwatch.Frequency`.
- `Stopwatch` usa la performance counter del sistema, con buena resolución y precisión relativa.

6) Warm-up
- Realiza `WarmupIters` envíos/recepciones sin medir para estabilizar JIT, rutas TCP y caches.
- Reduce sesgos de medición por initial JIT compilations y cold caches.

7) Medición
- En cada iteración:
  - `t0 = Stopwatch.GetTimestamp()`
  - enviar todo el `MessageSize` con un loop que asegura `Send` completo
  - recibir todo el `MessageSize` con un loop que asegura `Receive` completo
  - `t1 = Stopwatch.GetTimestamp()` y almacenar `TicksToNanoseconds(t1 - t0)`
- La medición incluye: copia user->kernel en `send`, trayecto kernel->servidor->kernel, procesamiento del servidor y copia kernel->user en `receive`.

8) Guardar CSV
- Archivo con columnas `iter,rtt_ns` para análisis offline y trazabilidad.

9) Estadísticos y percentiles
- Ordena `rttsNs` y calcula `min`, `max`, `mean` y percentiles (p50, p90, p95, p99).
- Percentiles son fundamentales para caracterizar la cola de latencias y detectar outliers.

10) Guardar resumen
- Archivo de texto con metadatos del equipo y resultados, expresados en nanosegundos.

## Por qué estas técnicas ayudan
- Warm-up estabiliza JIT y caches, evitando que las primeras mediciones estén sesgadas.
- `NoDelay` evita batching de pequeñas escrituras que introducirían latencia artificial.
- Prealocar y reutilizar buffers minimiza overhead por GC y allocs.
- Usar `Stopwatch` y convertir a ns da unidades finas para análisis en micro/ nanosegundos.
- Asegurar `Send`/`Receive` completos evita mediciones erróneas por partial syscalls.

## Sesgos y limitaciones de la medición
- El RTT incluye costes de copia user↔kernel y procesamiento del servidor; no es una medida "on-wire" puramente de red.
- GC puede introducir outliers; hay mitigaciones (calentamiento, pinnear buffers, NoGCRegion).
- El temporizador está en userland; no hay timestamps hardware ni sincronización entre cliente y servidor (no necesaria para RTT pero útil para medidas de una sola vía).
- Cambios de afinidad de CPU, plan de energía y procesos background influyen en los percentiles altos.

## Recomendaciones para mayor consistencia
1. Forzar GC y/o evitar GC durante medición: `GC.Collect()` antes de medir; considerar `GC.TryStartNoGCRegion()` si es viable.
2. Pinnear buffers con `GCHandle.Alloc(buffer, GCHandleType.Pinned)` para evitar relocations.
3. Fijar afinidad de CPU para cliente y servidor: `Process.ProcessorAffinity`.
4. Establecer plan de energía en "High Performance" y minimizar procesos que puedan interferir (AV, indexadores, etc.).
5. Aumentar `MeasureIters` si se quieren estimaciones más estables de p99/p99.9.
6. Registrar p99.9 o usar trimming de outliers cuando se requiera comparaciones limpias.

## Checklist para reproducir
1. Colocar el sistema en plan de energía alto y cerrar aplicaciones innecesarias.
2. Ejecutar el servidor.
3. Ejecutar el cliente.
4. Analizar `logs/latencies_{ts}.csv` y `logs/summary_{ts}.txt`.

## Siguientes pasos sugeridos
- Automatizar la ejecución (script PowerShell) que lanza servidor y cliente, recoge varios runs y consolida resultados.
- Implementar pinneado de buffers y afinidad de CPU en ambos binarios y repetir la prueba.
- Considerar IPC alternativo (pipes, MMF) o bypass de kernel (en Linux) para latencias aún más bajas.

---

_Archivo generado automáticamente: documentación del `Program.cs` del cliente para mantener un historial y facilitar reproducibilidad de pruebas de latencia._
