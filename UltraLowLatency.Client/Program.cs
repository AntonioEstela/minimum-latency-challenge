using System.Runtime.InteropServices;

using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Globalization;
using System.Text;

// === Parámetros ===
const string Host = "127.0.0.1";
const int Port = 5055;
const int MessageSize = 32;      // bytes fijos
const int WarmupIters = 5_000;   // iteraciones para calentar
const int MeasureIters = 100_000;// iteraciones medidas
const bool PinProcessHighPriority = true;
const string OutDir = "logs";

// === Afinidad / Prioridad (opcional pero recomendado) ===
if (PinProcessHighPriority)
{
    try
    {
        Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;
        Thread.CurrentThread.Priority = ThreadPriority.Highest;
    }
    catch { }
}

Directory.CreateDirectory(OutDir);
string ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
string csvPath = Path.Combine(OutDir, $"latencies_{ts}.csv");
string summaryPath = Path.Combine(OutDir, $"summary_{ts}.txt");

// === Conectar socket ===
var ip = IPAddress.Parse(Host);
var ep = new IPEndPoint(ip, Port);
using var sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
sock.NoDelay = true;
sock.ReceiveBufferSize = MessageSize;
sock.SendBufferSize = MessageSize;
sock.Connect(ep);
Console.WriteLine($"[Client] Connected to {ep}");

// === Buffers prealocados ===
var sendBuf = new byte[MessageSize];
var recvBuf = new byte[MessageSize];
// Mensaje fijo para evitar allocs/variaciones
for (int i = 0; i < MessageSize; i++) sendBuf[i] = (byte)(i & 0xFF);

// === Timestamp helpers ===
static double TicksToNanoseconds(long ticks)
{
    // Stopwatch.Frequency = ticks por segundo
    // ns = (ticks * 1_000_000_000) / Frequency
    return (double)ticks * 1_000_000_000.0 / Stopwatch.Frequency;
}

// === Warm-up ===
var sw = new Stopwatch();
for (int i = 0; i < WarmupIters; i++)
{
    // enviar
    int sent = 0;
    while (sent < MessageSize)
        sent += sock.Send(sendBuf, sent, MessageSize - sent, SocketFlags.None);

    // recibir eco
    int read = 0;
    while (read < MessageSize)
        read += sock.Receive(recvBuf, read, MessageSize - read, SocketFlags.None);
}
Console.WriteLine($"[Client] Warm-up done: {WarmupIters} iters");

// === Medición ===
var rttsNs = new double[MeasureIters];
for (int i = 0; i < MeasureIters; i++)
{
    // timestamp antes de enviar
    long t0 = Stopwatch.GetTimestamp();

    // enviar
    int sent = 0;
    while (sent < MessageSize)
        sent += sock.Send(sendBuf, sent, MessageSize - sent, SocketFlags.None);

    // recibir eco
    int read = 0;
    while (read < MessageSize)
        read += sock.Receive(recvBuf, read, MessageSize - read, SocketFlags.None);

    long t1 = Stopwatch.GetTimestamp();
    rttsNs[i] = TicksToNanoseconds(t1 - t0);
}

// === Guardar CSV y resumen ===
using (var w = new StreamWriter(csvPath, false, new UTF8Encoding(false)))
{
    w.WriteLine("iter,rtt_ns");
    for (int i = 0; i < MeasureIters; i++)
        w.WriteLine($"{i},{rttsNs[i].ToString("F0", CultureInfo.InvariantCulture)}");
}

// Estadísticos
Array.Sort(rttsNs);
double Min = rttsNs[0];
double Max = rttsNs[^1];
double Mean = 0.0;
for (int i = 0; i < rttsNs.Length; i++) Mean += rttsNs[i];
Mean /= rttsNs.Length;

double Pct(double p)
{
    if (p <= 0) return rttsNs[0];
    if (p >= 1) return rttsNs[^1];
    var idx = (int)Math.Round(p * (rttsNs.Length - 1));
    return rttsNs[idx];
}

double P50 = Pct(0.50);
double P90 = Pct(0.90);
double P95 = Pct(0.95);
double P99 = Pct(0.99);

// Guardar resumen
using (var s = new StreamWriter(summaryPath, false, new UTF8Encoding(false)))
{
    s.WriteLine($"timestamp={DateTime.Now:O}");
    s.WriteLine($"host={Environment.MachineName}");
    s.WriteLine($"os={RuntimeInformation.OSDescription}");
    s.WriteLine($"processor_count={Environment.ProcessorCount}");
    s.WriteLine($"message_size_bytes={MessageSize}");
    s.WriteLine($"iters_warmup={WarmupIters}");
    s.WriteLine($"iters_measured={MeasureIters}");
    s.WriteLine();
    s.WriteLine("STATS (nanoseconds):");
    s.WriteLine($"min={Min:F0}");
    s.WriteLine($"p50={P50:F0}");
    s.WriteLine($"p90={P90:F0}");
    s.WriteLine($"p95={P95:F0}");
    s.WriteLine($"p99={P99:F0}");
    s.WriteLine($"max={Max:F0}");
    s.WriteLine($"mean={Mean:F0}");
    s.WriteLine();
    s.WriteLine("NOTE: 1,000 ns = 1 µs; 1,000,000 ns = 1 ms");
    s.WriteLine("Goal: < 1 ms (1,000,000 ns)");
}

Console.WriteLine($"[Client] Done. CSV: {csvPath}");
Console.WriteLine($"[Client] Summary: {summaryPath}");
