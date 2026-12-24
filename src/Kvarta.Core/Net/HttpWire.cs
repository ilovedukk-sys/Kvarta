using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Kvarta.Core.Net
{
    /// <summary>Writes HTTP/1.1 requests and reads responses on a blocking stream.</summary>
    public sealed class HttpWire
    {
        private const int MaxLineLength = 16 * 1024;
        private const int MaxHeaders = 200;
        private const int MaxBodyLength = 8 * 1024 * 1024;

        private readonly Stream _stream;
        private readonly byte[] _buffer = new byte[8192];
        private int _position;
        private int _length;

        public HttpWire(Stream stream)
        {
            _stream = stream;
        }

        /// <summary>False when the server is going to close the connection after the last response.</summary>
        public bool CanReuse { get; private set; }

        /// <summary>True once any byte of the current response has arrived.</summary>
        public bool ResponseStarted { get; private set; }

        public void Write(HttpRequest request)
        {
            ResponseStarted = false;
            var head = new StringBuilder();
            head.Append(request.Method).Append(' ').Append(request.Uri.PathAndQuery).Append(" HTTP/1.1\r\n");
            head.Append("Host: ").Append(request.Uri.Host).Append("\r\n");
            head.Append("Accept-Encoding: gzip\r\nConnection: keep-alive\r\n");
            foreach (var header in request.Headers)
            {
                if (header.Key.IndexOfAny(LineBreaks) >= 0 || header.Value.IndexOfAny(LineBreaks) >= 0)
                {
                    throw new ArgumentException("Line break in header " + header.Key);
                }
                head.Append(header.Key).Append(": ").Append(header.Value).Append("\r\n");
            }
            var body = request.Body;
            if (body != null || request.Method != "GET")
            {
                head.Append("Content-Length: ").Append(body == null ? 0 : body.Length).Append("\r\n");
            }
            head.Append("\r\n");

            // One write keeps the request in a single TLS record.
            var headBytes = Encoding.UTF8.GetBytes(head.ToString());
            var packet = new byte[headBytes.Length + (body == null ? 0 : body.Length)];
            Array.Copy(headBytes, packet, headBytes.Length);
            if (body != null) Array.Copy(body, 0, packet, headBytes.Length, body.Length);
            _stream.Write(packet, 0, packet.Length);
            _stream.Flush();
        }

        private static readonly char[] LineBreaks = { '\r', '\n' };

        public HttpResponse Read(string method)
        {
            CanReuse = false;
            int status;
            bool oldProtocol;
            IDictionary<string, string> headers;
            do
            {
                status = ReadStatus(out oldProtocol);
                headers = ReadHeaders();
            }
            while (status >= 100 && status < 200);

            var untilClose = false;
            byte[] body = null;
            if (method != "HEAD" && status != 204 && status != 304)
            {
                body = ReadBody(headers, out untilClose);
            }

            string connection;
            headers.TryGetValue("Connection", out connection);
            CanReuse = !oldProtocol && !untilClose &&
                       !string.Equals(connection, "close", StringComparison.OrdinalIgnoreCase);
            return new HttpResponse(status, headers, Unpack(headers, body));
        }

        private int ReadStatus(out bool oldProtocol)
        {
            var line = ReadLine();
            var parts = line.Split(new[] { ' ' }, 3);
            int status;
            if (parts.Length < 2 || !parts[0].StartsWith("HTTP/1.", StringComparison.Ordinal) ||
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out status))
            {
                throw new IOException("Unexpected answer from the server");
            }
            oldProtocol = parts[0] == "HTTP/1.0";
            return status;
        }

        private IDictionary<string, string> ReadHeaders()
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < MaxHeaders; i++)
            {
                var line = ReadLine();
                if (line.Length == 0) return headers;
                var colon = line.IndexOf(':');
                if (colon <= 0) continue;
                headers[line.Substring(0, colon).Trim()] = line.Substring(colon + 1).Trim();
            }
            throw new IOException("Too many headers");
        }

        private byte[] ReadBody(IDictionary<string, string> headers, out bool untilClose)
        {
            untilClose = false;
            string value;
            if (headers.TryGetValue("Transfer-Encoding", out value) &&
                value.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ReadChunks();
            }
            if (headers.TryGetValue("Content-Length", out value))
            {
                int length;
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out length) ||
                    length > MaxBodyLength)
                {
                    throw new IOException("Unacceptable response length");
                }
                var body = new byte[length];
                ReadExactly(body, length);
                return body;
            }
            untilClose = true;
            return ReadToEnd();
        }

        private byte[] ReadChunks()
        {
            using (var result = new MemoryStream())
            {
                while (true)
                {
                    var line = ReadLine();
                    var semicolon = line.IndexOf(';');
                    if (semicolon >= 0) line = line.Substring(0, semicolon);
                    int size;
                    if (!int.TryParse(line.Trim(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                            out size) || size < 0 || result.Length + size > MaxBodyLength)
                    {
                        throw new IOException("Unacceptable chunk");
                    }
                    if (size == 0)
                    {
                        while (ReadLine().Length > 0) { }
                        return result.ToArray();
                    }
                    var chunk = new byte[size];
                    ReadExactly(chunk, size);
                    result.Write(chunk, 0, size);
                    ReadLine();
                }
            }
        }

        private byte[] ReadToEnd()
        {
            using (var result = new MemoryStream())
            {
                while (true)
                {
                    if (_position == _length && !Fill()) return result.ToArray();
                    result.Write(_buffer, _position, _length - _position);
                    _position = _length;
                    if (result.Length > MaxBodyLength) throw new IOException("The response is too long");
                }
            }
        }

        private static byte[] Unpack(IDictionary<string, string> headers, byte[] body)
        {
            string encoding;
            if (body == null || body.Length == 0 || !headers.TryGetValue("Content-Encoding", out encoding) ||
                encoding.IndexOf("gzip", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return body;
            }
            using (var source = new GZipStream(new MemoryStream(body), CompressionMode.Decompress))
            using (var result = new MemoryStream())
            {
                var buffer = new byte[8192];
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    result.Write(buffer, 0, read);
                    if (result.Length > MaxBodyLength) throw new IOException("The response is too long");
                }
                return result.ToArray();
            }
        }

        private string ReadLine()
        {
            var line = new StringBuilder();
            while (true)
            {
                var value = ReadByte();
                if (value == '\n') return line.ToString();
                if (value != '\r') line.Append((char)value);
                if (line.Length > MaxLineLength) throw new IOException("The header line is too long");
            }
        }

        private int ReadByte()
        {
            if (_position == _length && !Fill()) throw new IOException("The server closed the connection");
            return _buffer[_position++];
        }

        private void ReadExactly(byte[] target, int count)
        {
            var done = 0;
            while (done < count)
            {
                if (_position == _length && !Fill()) throw new IOException("The server closed the connection");
                var part = Math.Min(count - done, _length - _position);
                Array.Copy(_buffer, _position, target, done, part);
                _position += part;
                done += part;
            }
        }

        private bool Fill()
        {
            _position = 0;
            _length = Math.Max(0, _stream.Read(_buffer, 0, _buffer.Length));
            if (_length > 0) ResponseStarted = true;
            return _length > 0;
        }
    }
}
