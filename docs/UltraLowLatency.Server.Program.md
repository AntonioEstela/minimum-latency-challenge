# UltraLowLatency.Server - Program.cs

## Propósito
Servidor TCP ultra-simple que acepta una única conexión en loopback (127.0.0.1:5055) y realiza un eco inmediato de mensajes de tamaño fijo (32 bytes). Está optimizado para minimizar latencia y jitter en la respuesta (RTT) reduciendo overhead, evitando allocations repetidas y eliminando comportamientos del stack TCP que introducen retrasos.

## Contrato
- Entrada: conexión TCP en el puerto 5055; el cliente envía mensajes de exactamente 32 bytes.
- Salida: por cada bloque de 32 bytes recibido, el servidor reenvía exactamente esos mismos 32 bytes.
- Errores/terminación: si `Receive` o `Send` devuelve 0, la conexión se considera cerrada y el servidor termina limpiamente.

## Parámetros importantes
- `Port = 5055` — puerto TCP.
- `MessageSize = 32` — tamaño fijo del mensaje (bytes).
- `PinProcessHighPriority = true` — intento de elevar prioridad de proceso/hilo para reducir jitter.

## Explicación por bloques

1) Afinidad / prioridad
- El código intenta elevar `Process.PriorityClass` y `Thread.CurrentThread.Priority` dentro de un `try/catch`.
- Objetivo: reducir la probabilidad de preemption del scheduler que introduzca jitter. Esto mejora la consistencia de tiempos, aunque no garantiza eliminación total del jitter.

2) Creación del socket y bind
- Se crea un `Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp)`.
- `ReuseAddress = true` para permitir rebind rápido en desarrollo.
- `Listen(backlog: 1)` y `Accept()` bloqueante: diseño sencillo y determinista, pensado para una única conexión de prueba.

3) Opciones del socket aceptado
- `NoDelay = true` (TCP_NODELAY): desactiva Nagle para evitar que pequeñas escrituras se acumulen y provoquen retrasos intencionados por el algoritmo.
- `ReceiveBufferSize` y `SendBufferSize` fijados en `MessageSize`: reduce cambios dinámicos de buffering del kernel y hace el comportamiento más predecible.

4) Buffers prealocados
- `var recvBuf = new byte[MessageSize];` y `var sendBuf = new byte[MessageSize];` (el servidor en el código reusa `recvBuf` para enviar).
- Evita allocations dentro del bucle principal y reduce presión de GC.

5) Bucle de eco
- El servidor lee en un bucle hasta recibir exactamente `MessageSize` bytes (porque `Receive` puede devolver menos) y luego envía hasta completar `MessageSize` bytes.
- Reusar el buffer recibido para enviar reduce copias.
- El diseño garantiza atomicidad a nivel de mensaje lógico y evita comportamientos impredecibles por partial reads/writes.

6) Cierre
- Si `Receive` o `Send` devuelve 0, se considera que la conexión fue cerrada y se limpian sockets y listener.

## Por qué estas técnicas reducen latencia/jitter
- Prealocar buffers y reusarlos evita que el GC se ejecute durante el bucle crítico.
- `NoDelay` evita latencia añadida por Nagle/aggregation.
- Tamaño de mensaje fijo simplifica la lógica y evita overhead por variaciones de tamaño.
- Priorizar proceso/hilo reduce la probabilidad de que el OS preempte el proceso durante mediciones críticas.
- Evitar threads adicionales y usar un modelo single-thread/blocking elimina overhead por cambios de contexto e interacción entre hilos.

## Limitaciones y consideraciones
- Los buffers no están "pinned"; el GC aún puede moverlos y provocar pausas. Para máxima consistencia, se puede usar `GCHandleType.Pinned`.
- Es single-thread y acepta solo una conexión; no está diseñado para producción ni para escalado, sino para pruebas deterministas.
- Depende del comportamiento de la pila TCP del OS (en Windows la pila loopback es muy rápida, pero aún hay overhead kernel-space).
- No utiliza timestamps kernel/hardware (SO_TIMESTAMP, NIC hw timestamps), por lo que las mediciones de tiempo deben hacerse desde el cliente.

## Recomendaciones / mejoras de bajo riesgo
- Pinnear buffers si es necesaria mayor estabilidad del GC: `GCHandle.Alloc(buffer, GCHandleType.Pinned)`.
- Fijar afinidad de CPU: `Process.GetCurrentProcess().ProcessorAffinity = new IntPtr(1 << cpuIndex)`.
- Mantener el proceso en un plan de energía de alta performance.
- Si la latencia es crítica y la máquina lo permite, reservar una CPU exclusiva para servidor/cliente para evitar interferencias.

## Uso reproducible (checklist)
1. Ejecutar el servidor: `dotnet .\UltraLowLatency.Server\bin\Release\net9.0\UltraLowLatency.Server.dll`.
2. Ejecutar el cliente (en otra consola): `dotnet .\UltraLowLatency.Client\bin\Release\net9.0\UltraLowLatency.Client.dll`.
3. Revisar los CSV y archivos de resumen generados por el cliente en `logs/`.

## Notas finales
Este servidor está pensado como un sujeto de pruebas: simple, determinista y con el mínimo trabajo por iteración para exponer el overhead real de la pila TCP y del código de aplicación. Para medir latencias "en producción" o a través de red real, existen otras consideraciones (NICs, drivers, switches, timestamping) que no cubre este diseño.
