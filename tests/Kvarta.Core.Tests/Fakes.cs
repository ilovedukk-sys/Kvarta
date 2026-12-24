using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Kvarta.Core.Auth;
using Kvarta.Core.Library;
using Kvarta.Core.Net;

namespace Kvarta.Core.Tests
{
    internal sealed class SystemEntropy : IEntropySource
    {
        public void Fill(byte[] buffer) => RandomNumberGenerator.Fill(buffer);
    }

    /// <summary>Connects directly, or through the HTTPS_PROXY tunnel when a sandbox requires one.</summary>
    internal sealed class TcpConnector : IConnector
    {
        private readonly int? _localPort;
        public int Opened;

        public TcpConnector(int? localPort = null) => _localPort = localPort;

        public async Task<Stream> ConnectAsync(string host, int port, CancellationToken token)
        {
            Interlocked.Increment(ref Opened);
            var proxy = Environment.GetEnvironmentVariable("HTTPS_PROXY");
            var client = new TcpClient();
            if (_localPort != null)
            {
                await client.ConnectAsync("127.0.0.1", _localPort.Value, token);
                return client.GetStream();
            }
            if (string.IsNullOrEmpty(proxy))
            {
                await client.ConnectAsync(host, port, token);
                return client.GetStream();
            }
            var uri = new Uri(proxy);
            await client.ConnectAsync(uri.Host, uri.Port, token);
            var stream = client.GetStream();
            var hello = Encoding.ASCII.GetBytes($"CONNECT {host}:{port} HTTP/1.1\r\nHost: {host}:{port}\r\n\r\n");
            await stream.WriteAsync(hello, token);
            var answer = "";
            while (!answer.EndsWith("\r\n\r\n")) answer += (char)stream.ReadByte();
            if (!answer.Contains(" 200 ")) throw new IOException(answer);
            return stream;
        }
    }

    internal sealed class MemoryTokenStore : ITokenStore
    {
        public TokenSet Tokens;

        public TokenSet Load() => Tokens == null ? null : new TokenSet
        {
            ClientId = Tokens.ClientId,
            RefreshToken = Tokens.RefreshToken,
            SignedInUtc = Tokens.SignedInUtc,
            AccessToken = Tokens.AccessToken,
            AccessExpiresUtc = Tokens.AccessExpiresUtc
        };

        public void Save(TokenSet tokens) => Tokens = tokens;
        public void Clear() => Tokens = null;
    }

    internal sealed class MemoryFiles : IFileStore
    {
        public readonly Dictionary<string, string> Files = new();
        public Task<string> ReadAsync(string name) => Task.FromResult(Files.GetValueOrDefault(name));
        public Task WriteAsync(string name, string text) { Files[name] = text; return Task.CompletedTask; }
        public Task ClearAsync() { Files.Clear(); return Task.CompletedTask; }
    }

    internal sealed class FakeHttp : IHttpClient
    {
        private readonly Queue<Func<HttpRequest, HttpResponse>> _answers = new();
        public readonly List<HttpRequest> Requests = new();
        public Func<HttpRequest, HttpResponse> Default;

        public FakeHttp Reply(int status, string body = "", params (string, string)[] headers)
        {
            _answers.Enqueue(_ => Make(status, body, headers));
            return this;
        }

        public FakeHttp Reply(Func<HttpRequest, HttpResponse> answer)
        {
            _answers.Enqueue(answer);
            return this;
        }

        public static HttpResponse Make(int status, string body = "", params (string, string)[] headers) =>
            new(status, headers.ToDictionary(h => h.Item1, h => h.Item2, StringComparer.OrdinalIgnoreCase),
                Encoding.UTF8.GetBytes(body));

        public Task<HttpResponse> SendAsync(HttpRequest request, CancellationToken token)
        {
            Requests.Add(request);
            return Task.FromResult(_answers.Count > 0 ? _answers.Dequeue()(request) : Default(request));
        }

        public string Line(int index) =>
            Requests[index].Method + " " + Requests[index].Uri.PathAndQuery.Replace("/v1", "");

        public string BodyOf(int index) => Encoding.UTF8.GetString(Requests[index].Body);
    }

    internal sealed class Clock
    {
        public DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        public DateTime Get() => Now;
    }

    internal sealed class ApiBench
    {
        public readonly FakeHttp Http = new();
        public readonly Clock Clock = new();
        public readonly MemoryTokenStore Store = new();
        public readonly List<TimeSpan> Pauses = new();
        public readonly AuthService Auth;
        public readonly SpotifyClient Client;

        public ApiBench()
        {
            Store.Tokens = new TokenSet
            {
                ClientId = "client", RefreshToken = "refresh-1", SignedInUtc = Clock.Now,
                AccessToken = "access-1", AccessExpiresUtc = Clock.Now.AddMinutes(30)
            };
            Auth = new AuthService(Http, Store, Clock.Get);
            Client = new SpotifyClient(Http, Auth, Clock.Get, (pause, _) =>
            {
                Pauses.Add(pause);
                return Task.CompletedTask;
            });
        }
    }
}
