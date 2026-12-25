using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Awa2Wx.Core;

namespace Awa2Wx.Cli;

/// <summary>
/// Tiny zero-dependency static file server for browser previews.
/// Uses TcpListener instead of HttpListener so it works without URL ACL / admin rights on Windows.
/// Development helper only; not hardened for public hosting.
/// </summary>
internal static class PreviewServer
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".svg"] = "image/svg+xml",
        [".ico"] = "image/x-icon",
        [".woff2"] = "font/woff2",
        [".txt"] = "text/plain; charset=utf-8",
    };

    public static void Serve(string directory, int port, bool openBrowser = false)
    {
        if (port <= 0 || port > 65535)
        {
            throw new CompileException($"Invalid port {port}. Use 1-65535.");
        }
        string full = Path.GetFullPath(directory);
        if (!Directory.Exists(full))
        {
            throw new CompileException($"Preview directory not found: '{full}'. Run 'awa2wx build' first.");
        }
        string root = File.Exists(Path.Combine(full, "preview", "index.html"))
            ? Path.Combine(full, "preview")
            : full;
        if (!File.Exists(Path.Combine(root, "index.html")))
        {
            throw new CompileException($"index.html not found in '{full}'. Pass the build output directory (contains preview/) or a preview directory.");
        }

        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        string url = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/";
        Console.WriteLine($"awa2wx preview server: {root}");
        Console.WriteLine($"  {url}  (Ctrl+C to stop)");
        if (openBrowser)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Console.WriteLine("  could not open browser: " + ex.Message);
            }
        }
        try
        {
            while (true)
            {
                using TcpClient client = listener.AcceptTcpClient();
                try
                {
                    HandleClient(client, root);
                }
                catch (IOException)
                {
                    // Browser closed connection early; ignore.
                }
                catch (ObjectDisposedException)
                {
                    // ignore
                }
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    private static void HandleClient(TcpClient client, string root)
    {
        client.ReceiveTimeout = 5000;
        client.SendTimeout = 5000;
        using NetworkStream stream = client.GetStream();
        var buffer = new byte[8192];
        var header = new MemoryStream();
        while (header.Length < 32 * 1024)
        {
            int read = stream.Read(buffer, 0, buffer.Length);
            if (read <= 0) break;
            header.Write(buffer, 0, read);
            if (EndsWithHeaders(header.GetBuffer(), (int)header.Length)) break;
        }
        if (header.Length == 0) return;
        string requestText = Encoding.ASCII.GetString(header.GetBuffer(), 0, (int)header.Length);
        string firstLine = requestText.Split('\n')[0].Trim();
        string[] parts = firstLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            WriteTextResponse(stream, 400, "Bad Request", "text/plain; charset=utf-8", "Bad request");
            return;
        }
        string method = parts[0].ToUpperInvariant();
        if (method != "GET" && method != "HEAD")
        {
            WriteTextResponse(stream, 405, "Method Not Allowed", "text/plain; charset=utf-8", "Method not allowed");
            return;
        }

        string rawTarget = parts[1];
        int query = rawTarget.IndexOf('?');
        if (query >= 0) rawTarget = rawTarget[..query];
        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(rawTarget);
        }
        catch (UriFormatException)
        {
            WriteTextResponse(stream, 400, "Bad Request", "text/plain; charset=utf-8", "Bad path");
            return;
        }
        decoded = decoded.Replace('\\', '/');
        if (decoded.EndsWith("/", StringComparison.Ordinal)) decoded += "index.html";
        string relative = decoded.TrimStart('/');
        if (relative.Length == 0) relative = "index.html";
        string rootWithSep = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        string file = Path.GetFullPath(Path.Combine(root, relative));
        if (!file.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            WriteTextResponse(stream, 403, "Forbidden", "text/plain; charset=utf-8", "Forbidden");
            return;
        }
        if (!File.Exists(file))
        {
            WriteTextResponse(stream, 404, "Not Found", "text/plain; charset=utf-8", "Not found: /" + relative);
            return;
        }
        byte[] body = File.ReadAllBytes(file);
        string contentType = ContentTypes.TryGetValue(Path.GetExtension(file), out string? ct) ? ct : "application/octet-stream";
        WriteResponse(stream, 200, "OK", contentType, body, method == "HEAD");
    }

    private static bool EndsWithHeaders(byte[] data, int length)
    {
        if (length < 4) return false;
        return data[length - 4] == '\r' && data[length - 3] == '\n' && data[length - 2] == '\r' && data[length - 1] == '\n';
    }

    private static void WriteTextResponse(NetworkStream stream, int code, string reason, string contentType, string text)
    {
        WriteResponse(stream, code, reason, contentType, Encoding.UTF8.GetBytes(text), headOnly: false);
    }

    private static void WriteResponse(NetworkStream stream, int code, string reason, string contentType, byte[] body, bool headOnly)
    {
        string headers =
            "HTTP/1.1 " + code.ToString(CultureInfo.InvariantCulture) + " " + reason + "\r\n" +
            "Content-Type: " + contentType + "\r\n" +
            "Content-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n" +
            "Cache-Control: no-store\r\n" +
            "Connection: close\r\n\r\n";
        byte[] headerBytes = Encoding.ASCII.GetBytes(headers);
        stream.Write(headerBytes, 0, headerBytes.Length);
        if (!headOnly && body.Length > 0) stream.Write(body, 0, body.Length);
        stream.Flush();
    }
}
