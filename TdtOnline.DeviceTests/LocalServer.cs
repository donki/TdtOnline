using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TdtOnline.DeviceTests;

/// <summary>
/// Servidor HTTP minimo en 127.0.0.1, dentro de la app de pruebas: las listas, las guias, un
/// logotipo y un audio inventados (General 1.6). Asi el banco no sale a la red (General 8.6).
/// </summary>
/// <remarks>Cada conexion se atiende aparte: ExoPlayer y los logotipos piden a la vez.</remarks>
public sealed class LocalServer
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Dictionary<string, (string Type, byte[] Body)> _routes = new(StringComparer.Ordinal);
    private readonly List<string> _paths = [];

    public LocalServer()
    {
        _listener.Start();
        Root = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        _ = Task.Run(AcceptAsync);
    }

    /// <summary>La raiz, sin barra final.</summary>
    public string Root { get; }

    public string Url(string path) => Root + path;

    /// <summary>Lo que contesta una ruta (sin consulta); lo que no esta da 404.</summary>
    public void Set(string path, string type, byte[] body)
    {
        lock (_routes)
            _routes[path] = (type, body);
    }

    public void Set(string path, string json) => Set(path, "application/json", Encoding.UTF8.GetBytes(json));

    public void Remove(string path)
    {
        lock (_routes)
            _routes.Remove(path);
    }

    /// <summary>Cuantas veces se ha pedido una ruta.</summary>
    public int Count(string path)
    {
        lock (_paths)
            return _paths.Count(p => p == path);
    }

    private async Task AcceptAsync()
    {
        while (true)
        {
            var client = await _listener.AcceptTcpClientAsync();
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var buffer = new byte[8192];
                var request = new StringBuilder();
                while (!request.ToString().Contains("\r\n\r\n"))
                {
                    var read = await stream.ReadAsync(buffer);
                    if (read == 0)
                        return;
                    request.Append(Encoding.ASCII.GetString(buffer, 0, read));
                }

                var target = request.ToString().Split("\r\n")[0].Split(' ').ElementAtOrDefault(1) ?? "/";
                var path = target.Split('?')[0];
                lock (_paths)
                    _paths.Add(path);

                (string Type, byte[] Body) route;
                bool found;
                lock (_routes)
                    found = _routes.TryGetValue(path, out route);

                var body = found ? route.Body : Encoding.ASCII.GetBytes("no esta");
                var head = $"HTTP/1.1 {(found ? "200 OK" : "404 Not Found")}\r\nContent-Type: {(found ? route.Type : "text/plain")}\r\n" +
                    $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
                await stream.WriteAsync(body);
            }
            catch (Exception)
            {
                // El cliente corto (ExoPlayer al cambiar de canal): nada que hacer.
            }
        }
    }
}
