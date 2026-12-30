using System.Net;
using System.Net.Sockets;
using System.Text;

namespace SLHomeBudgetManager.Sync.OAuth;

internal sealed class LoopbackServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();

    public LoopbackServer()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public int Port { get; }

    public string Origin => "http://127.0.0.1:" + Port;

    public async Task<LoopbackRequest> WaitForRequestAsync(CancellationToken cancellationToken)
    {
        var request = await TryWaitForRequestAsync(cancellationToken).ConfigureAwait(false);
        return request ?? throw new IOException("The browser closed the loopback connection.");
    }

    public async Task<LoopbackRequest?> TryWaitForRequestAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _cts.Token);
        var client = await _listener.AcceptTcpClientAsync(linked.Token).ConfigureAwait(false);
        try
        {
            using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(linked.Token);
            readTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            return await ReadRequestAsync(client, readTimeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && !_cts.IsCancellationRequested)
        {
            client.Dispose();
            return null;
        }
        catch (IOException)
        {
            client.Dispose();
            return null;
        }
        catch (SocketException)
        {
            client.Dispose();
            return null;
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        _cts.Dispose();
    }

    private static async Task<LoopbackRequest> ReadRequestAsync(TcpClient client, CancellationToken cancellationToken)
    {
        var stream = client.GetStream();
        var buffer = new byte[8192];
        var received = new MemoryStream();
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                break;
            }

            received.Write(buffer, 0, read);
            var text = Encoding.UTF8.GetString(received.ToArray());
            var headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (headerEnd < 0)
            {
                continue;
            }

            var header = text[..headerEnd];
            var body = text[(headerEnd + 4)..];
            var contentLength = ReadContentLength(header);
            while (Encoding.UTF8.GetByteCount(body) < contentLength)
            {
                read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (read <= 0)
                {
                    break;
                }

                received.Write(buffer, 0, read);
                text = Encoding.UTF8.GetString(received.ToArray());
                body = text[(headerEnd + 4)..];
            }

            return new LoopbackRequest(client, stream, header, body);
        }

        client.Dispose();
        throw new IOException("The browser closed the loopback connection.");
    }

    private static int ReadContentLength(string header)
    {
        var lines = header.Split("\r\n");
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(lines[i]["Content-Length:".Length..].Trim(), out var length))
            {
                return length;
            }
        }

        return 0;
    }
}

internal sealed class LoopbackRequest : IDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;

    public LoopbackRequest(TcpClient client, NetworkStream stream, string header, string body)
    {
        _client = client;
        _stream = stream;
        Header = header;
        Body = body;
        var firstLine = header.Split("\r\n")[0];
        var parts = firstLine.Split(' ');
        Method = parts.Length > 0 ? parts[0] : "GET";
        Target = parts.Length > 1 ? parts[1] : "/";
    }

    public string Method { get; }

    public string Target { get; }

    public string Header { get; }

    public string Body { get; }

    public string Path
    {
        get
        {
            var query = Target.IndexOf('?', StringComparison.Ordinal);
            return query < 0 ? Target : Target[..query];
        }
    }

    public string Query
    {
        get
        {
            var query = Target.IndexOf('?', StringComparison.Ordinal);
            return query < 0 ? string.Empty : Target[(query + 1)..];
        }
    }

    public string? QueryValue(string name)
    {
        var pairs = Query.Split('&', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < pairs.Length; i++)
        {
            var pair = pairs[i];
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            var key = eq < 0 ? pair : pair[..eq];
            if (!string.Equals(Uri.UnescapeDataString(key), name, StringComparison.Ordinal))
            {
                continue;
            }

            return eq < 0 ? string.Empty : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
        }

        return null;
    }

    public async Task WriteHtmlAsync(string html, int status = 200)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var header = "HTTP/1.1 " + status + " OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: "
            + body.Length + "\r\nConnection: close\r\n\r\n";
        var headerBytes = Encoding.ASCII.GetBytes(header);
        await _stream.WriteAsync(headerBytes).ConfigureAwait(false);
        await _stream.WriteAsync(body).ConfigureAwait(false);
        await _stream.FlushAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        _stream.Dispose();
        _client.Dispose();
    }
}
