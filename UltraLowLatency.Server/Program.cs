using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

const int Port = 5055;
const int MessageSize = 32; // bytes fijos (cache-friendly)
const bool PinProcessHighPriority = true;

if (PinProcessHighPriority)
{
    try
    {
        // Alta prioridad del proceso e hilo para reducir jitter
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.High;
        System.Threading.Thread.CurrentThread.Priority = System.Threading.ThreadPriority.Highest;
    }
    catch { }
}

var ip = IPAddress.Loopback; // 127.0.0.1
var ep = new IPEndPoint(ip, Port);

var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
listener.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
listener.Bind(ep);
listener.Listen(backlog: 1);

Console.WriteLine($"[Server] Listening on {ep}...");
using var handler = listener.Accept();
Console.WriteLine($"[Server] Accepted {handler.RemoteEndPoint}");

handler.NoDelay = true; // Desactiva Nagle
// Buffers chicos y predecibles (esto ayuda a evitar latencias por cambios de tamaño)
handler.ReceiveBufferSize = MessageSize;
handler.SendBufferSize = MessageSize;

// Buffers prealocados
var recvBuf = new byte[MessageSize];
var sendBuf = new byte[MessageSize];

while (true)
{
    // Leer exactamente MessageSize bytes
    int read = 0;
    while (read < MessageSize)
    {
        var r = handler.Receive(recvBuf, read, MessageSize - read, SocketFlags.None);
        if (r == 0) goto End; // conexión cerrada
        read += r;
    }

    // Eco inmediato (copiamos tal cual o reusamos el mismo buffer)
    // Para minimizar overhead, enviamos el mismo buffer que recibimos.
    int sent = 0;
    while (sent < MessageSize)
    {
        var s = handler.Send(recvBuf, sent, MessageSize - sent, SocketFlags.None);
        if (s == 0) goto End;
        sent += s;
    }
}

End:
handler.Close();
listener.Close();
Console.WriteLine("[Server] Closed.");
