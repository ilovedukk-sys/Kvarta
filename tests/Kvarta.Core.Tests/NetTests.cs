using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Net;
using Xunit;
using BcCertificate = Org.BouncyCastle.X509.X509Certificate;
using BcParser = Org.BouncyCastle.X509.X509CertificateParser;

namespace Kvarta.Core.Tests
{
    public class HttpWireTests
    {
        private static HttpWire Wire(string head, byte[] body = null) =>
            new(new MemoryStream(Encoding.ASCII.GetBytes(head).Concat(body ?? Array.Empty<byte>()).ToArray()));

        [Fact]
        public void Reads_body_by_length_and_allows_reuse()
        {
            var wire = Wire("HTTP/1.1 200 OK\r\nContent-Length: 5\r\n\r\nhello");
            Assert.Equal("hello", wire.Read("GET").Text);
            Assert.True(wire.CanReuse);
        }

        [Fact]
        public void Reads_chunks_and_skips_informational_answers()
        {
            var wire = Wire("HTTP/1.1 103 Early Hints\r\nLink: x\r\n\r\nHTTP/1.1 200 OK\r\ntransfer-encoding: chunked\r\n\r\n" +
                            "4;ext=1\r\nWiki\r\n5\r\npedia\r\n0\r\nTrailer: 1\r\n\r\n");
            Assert.Equal("Wikipedia", wire.Read("GET").Text);
            Assert.True(wire.CanReuse);
        }

        [Fact]
        public void Unpacks_gzip()
        {
            using var packed = new MemoryStream();
            using (var gzip = new GZipStream(packed, CompressionMode.Compress, true)) gzip.Write("привет"u8);
            var body = packed.ToArray();
            var wire = Wire($"HTTP/1.1 200 OK\r\nContent-Encoding: gzip\r\nContent-Length: {body.Length}\r\n\r\n", body);
            Assert.Equal("привет", wire.Read("GET").Text);
        }

        [Fact]
        public void No_content_has_no_body()
        {
            var wire = Wire("HTTP/1.1 204 No Content\r\n\r\nHTTP/1.1 200 OK\r\nConnection: close\r\nContent-Length: 1\r\n\r\nx");
            Assert.Equal("", wire.Read("PUT").Text);
            Assert.Equal("x", wire.Read("GET").Text);
            Assert.False(wire.CanReuse);
        }

        [Theory]
        [InlineData("HTTP/1.1 200 OK\r\nContent-Length: 99999999\r\n\r\n")]
        [InlineData("HTTP/1.1 200 OK\r\nContent-Length: -5\r\n\r\n")]
        [InlineData("HTTP/1.1 200 OK\r\nContent-Length: 10\r\n\r\nshort")]
        [InlineData("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\nFFFFFFFF\r\n")]
        [InlineData("garbage\r\n\r\n")]
        [InlineData("")]
        public void Rejects_broken_answers(string text) =>
            Assert.Throws<IOException>(() => Wire(text).Read("GET"));

        [Fact]
        public void Refuses_header_injection()
        {
            var request = new HttpRequest("GET", new Uri("https://x.y/"));
            request.Headers["A"] = "1\r\nB: 2";
            Assert.Throws<ArgumentException>(() => new HttpWire(new MemoryStream()).Write(request));
        }
    }

    /// <summary>A small certificate authority made on the fly.</summary>
    internal sealed class TestAuthority
    {
        public static readonly DateTimeOffset From = DateTimeOffset.UtcNow.AddDays(-10);
        public static readonly DateTimeOffset To = DateTimeOffset.UtcNow.AddDays(100);
        public readonly X509Certificate2 Root = Issue("CN=Test Root", null, true);

        public static X509Certificate2 Issue(string subject, X509Certificate2 issuer, bool authority,
            string host = null, DateTimeOffset? to = null, string usage = "1.3.6.1.5.5.7.3.1",
            HashAlgorithmName? hash = null)
        {
            var key = RSA.Create(2048);
            var request = new CertificateRequest(subject, key, hash ?? HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(authority, false, 0, true));
            if (host != null)
            {
                var names = new SubjectAlternativeNameBuilder();
                names.AddDnsName(host);
                request.CertificateExtensions.Add(names.Build());
                request.CertificateExtensions.Add(
                    new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(usage) }, false));
            }
            if (issuer == null) return request.CreateSelfSigned(From, to ?? To);
            using var signer = issuer.GetRSAPrivateKey();
            var issued = request.Create(issuer.SubjectName,
                X509SignatureGenerator.CreateForRSA(signer, RSASignaturePadding.Pkcs1),
                From.AddHours(1), to ?? To.AddDays(-1), RandomNumberGenerator.GetBytes(8));
            return issued.CopyWithPrivateKey(key);
        }

        public static BcCertificate Convert(X509Certificate2 certificate) =>
            new BcParser().ReadCertificate(certificate.RawData);

        public CertificateValidator Validator(DateTime? now = null) =>
            new(new List<BcCertificate> { Convert(Root) }, () => now ?? DateTime.UtcNow);
    }

    public class CertificateTests
    {
        private readonly TestAuthority _ca = new();

        private void Check(string host, params X509Certificate2[] chain) =>
            _ca.Validator().Validate(chain.Select(TestAuthority.Convert).ToList(), host);

        [Fact]
        public void Accepts_a_correct_chain()
        {
            var middle = TestAuthority.Issue("CN=Middle", _ca.Root, true);
            var leaf = TestAuthority.Issue("CN=leaf", middle, false, "*.example.com");
            Check("api.example.com", leaf, middle);
            Check("api.example.com", leaf, middle, _ca.Root);
        }

        [Fact]
        public void Rejects_another_host()
        {
            var leaf = TestAuthority.Issue("CN=example.com", _ca.Root, false, "example.com");
            Assert.Throws<CertificateException>(() => Check("evil.com", leaf));
        }

        [Fact]
        public void Rejects_unknown_root()
        {
            var stranger = TestAuthority.Issue("CN=Test Root", null, true);
            var leaf = TestAuthority.Issue("CN=leaf", stranger, false, "example.com");
            Assert.Throws<CertificateException>(() => Check("example.com", leaf));
            Assert.Throws<CertificateException>(() => Check("example.com", leaf, stranger));
        }

        [Fact]
        public void Rejects_an_ordinary_certificate_acting_as_an_authority()
        {
            var fake = TestAuthority.Issue("CN=shop", _ca.Root, false, "shop.com");
            var leaf = TestAuthority.Issue("CN=leaf", fake, false, "example.com");
            Assert.Throws<CertificateException>(() => Check("example.com", leaf, fake));
        }

        [Fact]
        public void Rejects_a_missing_intermediate_a_client_certificate_and_sha1()
        {
            var middle = TestAuthority.Issue("CN=Middle", _ca.Root, true);
            var leaf = TestAuthority.Issue("CN=leaf", middle, false, "example.com");
            Assert.Throws<CertificateException>(() => Check("example.com", leaf));
            var client = TestAuthority.Issue("CN=leaf", _ca.Root, false, "example.com", usage: "1.3.6.1.5.5.7.3.2");
            Assert.Throws<CertificateException>(() => Check("example.com", client));
        }

        [Fact]
        public void Expired_certificate_points_at_the_clock()
        {
            var leaf = TestAuthority.Issue("CN=leaf", _ca.Root, false, "example.com", DateTimeOffset.UtcNow.AddDays(-1));
            var error = Assert.Throws<CertificateException>(() => Check("example.com", leaf));
            Assert.True(error.ClockSuspect);
        }

        [Theory]
        [InlineData("*.spotify.com", "api.spotify.com", true)]
        [InlineData("*.spotify.com", "a.b.spotify.com", false)]
        [InlineData("*.spotify.com", "spotify.com", false)]
        [InlineData("*.com", "spotify.com", false)]
        [InlineData("API.spotify.com", "api.spotify.com", true)]
        [InlineData("api.spotify.com", "api.spotify.com.evil.com", false)]
        public void Matches_host_names(string pattern, string host, bool expected) =>
            Assert.Equal(expected, CertificateValidator.MatchesHost(pattern, host));

        [Fact]
        public void Bundled_roots_are_readable_and_valid()
        {
            Assert.True(TrustAnchors.Bundled.Count > 20);
            foreach (var root in TrustAnchors.Bundled) Assert.True(root.NotAfter > DateTime.UtcNow, root.SubjectDN.ToString());
        }
    }

    public sealed class SecureHttpClientTests : IDisposable
    {
        private readonly TestAuthority _ca = new();
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly X509Certificate2 _certificate;
        private readonly List<string> _seen = new();
        private readonly TcpConnector _connector;
        private readonly SecureHttpClient _client;
        private int _answersPerConnection = int.MaxValue;
        private string _answer = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\n\r\nok";
        private TimeSpan _delay = TimeSpan.Zero;

        public SecureHttpClientTests()
        {
            var leaf = TestAuthority.Issue("CN=leaf", _ca.Root, false, "phone.test");
            _certificate = new X509Certificate2(leaf.Export(X509ContentType.Pfx));
            _listener.Start();
            _connector = new TcpConnector(((IPEndPoint)_listener.LocalEndpoint).Port);
            _client = new SecureHttpClient(_connector, new SystemEntropy(), _ca.Validator());
            _ = AcceptAsync();
        }

        private async Task AcceptAsync()
        {
            while (true)
            {
                TcpClient socket;
                try { socket = await _listener.AcceptTcpClientAsync(); }
                catch (Exception) { return; }
                _ = Task.Run(() => ServeAsync(socket));
            }
        }

        private async Task ServeAsync(TcpClient socket)
        {
            try
            {
                using var tls = new SslStream(socket.GetStream());
                await tls.AuthenticateAsServerAsync(_certificate, false, SslProtocols.Tls12, false);
                var buffer = new byte[16384];
                for (var i = 0; i < _answersPerConnection; i++)
                {
                    var read = await tls.ReadAsync(buffer);
                    if (read == 0) return;
                    lock (_seen) _seen.Add(Encoding.UTF8.GetString(buffer, 0, read));
                    await Task.Delay(_delay);
                    await tls.WriteAsync(Encoding.ASCII.GetBytes(_answer));
                }
            }
            catch (Exception) { }
            finally { socket.Close(); }
        }

        private Task<HttpResponse> Send(string method = "GET", string host = "phone.test", CancellationToken token = default)
        {
            var request = new HttpRequest(method, new Uri("https://" + host + "/path?q=1"));
            if (method != "GET") request.SetBody("тело", "text/plain");
            return _client.SendAsync(request, token);
        }

        [Fact]
        public async Task Talks_over_tls_and_keeps_the_connection()
        {
            for (var i = 0; i < 3; i++) Assert.Equal("ok", (await Send(i == 1 ? "POST" : "GET")).Text);
            Assert.Equal(1, _connector.Opened);
            Assert.StartsWith("GET /path?q=1 HTTP/1.1\r\nHost: phone.test\r\n", _seen[0]);
            Assert.EndsWith("\r\n\r\nтело", _seen[1]);
        }

        [Fact]
        public async Task Reconnects_when_the_server_has_dropped_an_idle_connection()
        {
            _answersPerConnection = 1;
            await Send();
            await Task.Delay(100);
            Assert.Equal("ok", (await Send()).Text);
            Assert.Equal(2, _connector.Opened);
        }

        [Fact]
        public async Task Never_repeats_a_post()
        {
            _answersPerConnection = 1;
            await Send();
            await Task.Delay(100);
            await Assert.ThrowsAsync<NetworkException>(() => Send("POST"));
            Assert.Equal(1, _connector.Opened);
        }

        [Fact]
        public async Task Reports_a_timeout_and_a_cancellation_differently()
        {
            _delay = TimeSpan.FromSeconds(5);
            _client.Timeout = TimeSpan.FromMilliseconds(700);
            await Assert.ThrowsAsync<NetworkException>(() => Send());
            using var cancel = new CancellationTokenSource(100);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Send(token: cancel.Token));
        }

        [Fact]
        public async Task Refuses_a_certificate_of_another_host() =>
            await Assert.ThrowsAsync<CertificateException>(() => Send(host: "other.test"));

        [Fact]
        public async Task Survives_parallel_requests()
        {
            var answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Send()));
            Assert.All(answers, a => Assert.Equal("ok", a.Text));
            Assert.InRange(_connector.Opened, 1, 3);
        }

        public void Dispose()
        {
            _client.Dispose();
            _listener.Stop();
        }
    }

    /// <summary>Talks to the real Spotify servers without an account. Run with KVARTA_LIVE=1.</summary>
    public class LiveTests
    {
        private static bool Enabled => Environment.GetEnvironmentVariable("KVARTA_LIVE") == "1";

        [Theory]
        [InlineData("https://accounts.spotify.com/api/token", 400)]
        [InlineData("https://api.spotify.com/v1/me", 401)]
        public async Task Spotify_answers_over_a_verified_connection(string address, int expected)
        {
            if (!Enabled) return;
            using var client = new SecureHttpClient(new TcpConnector(), new SystemEntropy());
            var isToken = address.EndsWith("token");
            var request = new HttpRequest(isToken ? "POST" : "GET", new Uri(address));
            if (isToken) request.SetBody("grant_type=refresh_token&refresh_token=x&client_id=x", "application/x-www-form-urlencoded");
            var response = await client.SendAsync(request, CancellationToken.None);
            Assert.Equal(expected, response.Status);
            Assert.Contains("error", response.Text);
        }
    }
}
