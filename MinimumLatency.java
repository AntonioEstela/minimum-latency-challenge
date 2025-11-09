import java.util.concurrent.atomic.AtomicInteger;

/**
 * Sistema de medición de latencia ultrabaja entre hilos.
 * <p>
 * Crea un hilo servidor que escucha permanentemente un estímulo publicado
 * por el hilo principal y responde de inmediato. El hilo principal mide
 * el tiempo de ida y vuelta (RTT) en nanosegundos y lo reporta en milisegundos.
 * <p>
 * Requisitos cubiertos:
 * <ul>
 *   <li>Escucha permanente: el hilo servidor permanece en bucle atendiendo estímulos.</li>
 *   <li>Respuesta específica: el servidor publica una respuesta al recibir el estímulo.</li>
 *   <li>Medición de tiempo: se registra el RTT desde el envío hasta la recepción de la respuesta.</li>
 * </ul>
 */
public class MinimumLatency {

  private static volatile boolean running = true;

  /**
   * Secuencia de solicitudes publicada por el cliente (hilo principal).
   */
  static final AtomicInteger requestSequence = new AtomicInteger(0);

  /**
   * Secuencia de respuestas publicada por el servidor.
   */
  static final AtomicInteger responseSequence = new AtomicInteger(0);

  /**
   * Punto de entrada principal. Ejecuta un calentamiento breve, realiza N mediciones de RTT
   * y reporta promedio y máximo en milisegundos.
   *
   * @param args argumentos de línea de comandos (no utilizados)
   */
  public static void main(String[] args) {
    final int sampleCount = 200_000;
    final long[] latencyNs = new long[sampleCount];

    Thread serverThread = new Thread(() -> {
      int lastSeenRequest = 0;
      while (running) {
        int currentRequest = requestSequence.get();
        if (currentRequest != lastSeenRequest) {
          responseSequence.lazySet(currentRequest);
          lastSeenRequest = currentRequest;
        }
        Thread.onSpinWait();
      }
    }, "server");

    serverThread.setPriority(Thread.MAX_PRIORITY);
    serverThread.start();
    Thread.currentThread().setPriority(Thread.MAX_PRIORITY);

    warmup(1_000);

    for (int i = 1; i <= sampleCount; i++) {
      long t1 = System.nanoTime();
      requestSequence.lazySet(i);
      while (responseSequence.get() != i) {
        Thread.onSpinWait();
      }
      long t2 = System.nanoTime();
      latencyNs[i - 1] = t2 - t1;
    }

    running = false;
    serverThread.interrupt();

    printSummaryMs(latencyNs);
  }

  /**
   * Fase breve de calentamiento para estabilizar JIT y cachés antes de medir.
   *
   * @param iterations número de iteraciones de calentamiento
   */
  private static void warmup(int iterations) {
    for (int i = 1; i <= iterations; i++) {
      requestSequence.lazySet(i);
      while (responseSequence.get() != i) {
        Thread.onSpinWait();
      }
    }
  }

  /**
   * Imprime el promedio y el máximo del RTT en milisegundos.
   *
   * @param samplesNs arreglo de latencias en nanosegundos
   */
  private static void printSummaryMs(long[] samplesNs) {
    double totalNs = 0;
    long maxNs = Long.MIN_VALUE;
    for (long ns : samplesNs) {
      totalNs += ns;
      if (ns > maxNs) maxNs = ns;
    }
    double avgMs = totalNs / samplesNs.length / 1_000_000.0;
    double maxMs = maxNs / 1_000_000.0;

    System.out.printf("RTT promedio: %.6f ms%n", avgMs);
    System.out.printf("RTT máximo:   %.6f ms%n", maxMs);
  }
}
