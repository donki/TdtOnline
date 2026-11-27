using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TdtOnline.Tests;

/// <summary>
/// Servidor HTTP minimo en 127.0.0.1 y un puerto libre, dentro del propio proceso: contesta siempre
/// lo mismo, o lo que diga una funcion segun la ruta pedida. Sirve para probar las descargas sin
/// salir del equipo (nada de red externa).
/// </summary>
internal sealed class LoopbackServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Func<string, (int Status, string Body)> _respond;

    public LoopbackServer(string body, int status = 200) : this(_ => (status, body))
    {
    }

    /// <param name="respond">Con la ruta pedida (con su consulta), el codigo y el cuerpo de la respuesta.</param>
    public LoopbackServer(Func<string, (int Status, string Body)> respond)
    {
        _respond = respond;
        _listener.Start();
        Root = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        Url = Root + "/lista";
        _ = ServeAsync();
    }

    /// <summary>La raiz del servidor, sin barra final.</summary>
    public string Root { get; }

    public string Url { get; }

    public int Requests { get; private set; }

    /// <summary>Las rutas pedidas, en orden.</summary>
    public List<string> Paths { get; } = [];

    /// <summary>Las cabeceras Authorization recibidas, en orden (null si no venia).</summary>
    public List<string?> Authorizations { get; } = [];

    private async Task ServeAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                var stream = client.GetStream();
                var buffer = new byte[8192];
                var request = new StringBuilder();
                while (!request.ToString().Contains("\r\n\r\n"))
                {
                    var read = await stream.ReadAsync(buffer, _stop.Token);
                    if (read == 0)
                        break;
                    request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                var lines = request.ToString().Split("\r\n");
                var path = lines[0].Split(' ').ElementAtOrDefault(1) ?? "/";
                var auth = lines.FirstOrDefault(l => l.StartsWith("Authorization:", StringComparison.OrdinalIgnoreCase));
                lock (Paths)
                {
                    Paths.Add(path);
                    Authorizations.Add(auth?["Authorization:".Length..].Trim());
                }

                Requests++;
                var (status, text) = _respond(path);
                var body = Encoding.UTF8.GetBytes(text);
                var head = $"HTTP/1.1 {status} X\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head), _stop.Token);
                await stream.WriteAsync(body, _stop.Token);
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }
}
