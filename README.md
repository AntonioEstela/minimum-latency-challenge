# Reto de Latencia Mínima

**Objetivo del reto:** diseñar y construir un sistema que, ante un estímulo (mensaje), responda con otro mensaje con **latencia mínima**, preferiblemente **< 1 ms** (tiempo entre enviar y recibir la respuesta).

Este repositorio contiene una implementación **simple, portable y de muy baja latencia** en **Java** que cumple los requisitos:

- ✅ **Escucha permanente** de peticiones/estímulos
- ✅ **Respuesta específica inmediata** al recibir cada estímulo
- ✅ **Medición del tiempo transcurrido (RTT)** en **milisegundos (ms)**

---

## 1) Descripción detallada de la arquitectura

**Topología:** un proceso con **dos hilos** comunicándose por **memoria compartida intra-proceso**:

- **Hilo Servidor (listener/responder):** permanece en **bucle de escucha** revisando un contador atómico. Cuando detecta un nuevo estímulo, **publica la respuesta** actualizando otro contador atómico.
- **Hilo Cliente (emisor/medidor):** publica el estímulo, espera la respuesta del servidor y **mide el tiempo de ida y vuelta (RTT)**.

**Primitivas:**
- `AtomicInteger requestSequence`: el cliente escribe un nuevo valor para indicar “hay estímulo”.
- `AtomicInteger responseSequence`: el servidor copia el mismo valor para confirmar “respuesta lista”.

**Sincronización y latencia:**
- Se usa **espera activa** con `Thread.onSpinWait()` para reducir al mínimo el retardo de despertar de hilos.
- No se usan sockets, E/S de kernel, bloqueos (`synchronized`) ni colas bloqueantes en el camino crítico.

## 2) Justificación de herramientas, lenguaje y metodología

- **Java (JDK 17/21+)**: ofrece una implementación **clara y portable** para todo el equipo. Las primitivas atómicas de `java.util.concurrent` permiten sincronización **sin bloqueos** y con **bajo jitter**.
- **Comunicación en memoria**: evita el coste de sistema operativo y red; es ideal para buscar **microsegundos** de latencia.
- **Espera activa (busy-wait)**: minimiza la latencia de reacción del servidor al estímulo a costa de usar CPU de manera sostenida (trade-off consciente para el reto).
- **Medición monotónica** con `System.nanoTime()`: reloj de **alta resolución** apto para intervalos muy cortos.
- **Simplicidad**: sin dependencias externas; el binario se compila y ejecuta con el JDK estándar, facilitando la **reproducibilidad**.

---

## 3) Medición de la latencia y resultados

**Magnitud:** la medición interna se hace en **nanosegundos** y se reporta en **milisegundos (ms)**:  
`ms = ns / 1,000,000`

**Procedimiento:**
1. **Calentamiento (warm-up):** ~1.000 iteraciones sin registrar resultados para estabilizar JIT y cachés.
2. **Medición:** ejecutar N iteraciones (por defecto, `N = 200.000`).
    - Tomar `t1 = System.nanoTime()` justo antes de publicar el estímulo.
    - Publicar estímulo: `requestSequence.lazySet(i)`.
    - Esperar la respuesta: bucle con `Thread.onSpinWait()` hasta que `responseSequence == i`.
    - Tomar `t2 = System.nanoTime()` al recibir la respuesta.
    - Registrar `RTT = t2 - t1`.
3. **Reporte:** se imprime **promedio (avg)** y **máximo (max)** del RTT en **ms**.

**Criterio de éxito:**
- **Promedio < 1.000 ms** (preferiblemente el máximo también < 1.000 ms).

> Los valores exactos dependen de hardware, plan de energía y carga del sistema. En equipos modernos, suele observarse **avg en decenas de microsegundos** (p. ej., `0.02 ms`) y máximos bien por debajo de `1 ms`.

---

## 4) Cómo ejecutar

Requisitos: **JDK 17+** (o 21+).

```bash
# Compilar
javac LowLatency.java

# Ejecutar
java LowLatency
```

Salida esperada (formato):
```
RTT promedio: 0.020000 ms
RTT máximo:   0.120000 ms
```