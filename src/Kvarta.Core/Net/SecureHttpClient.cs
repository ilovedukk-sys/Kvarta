using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Kvarta.Core.Net
{
    /// <summary>
    /// HTTPS client with keep-alive. Connections are reused as much as possible because
    /// a managed handshake takes noticeable time on phone hardware.
    /// </summary>
    public sealed class SecureHttpClient : IHttpClient, IDisposable
    {
        private const int MaxParallel = 3;
        private static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(50);
        private static readonly TimeSpan FreshLimit = TimeSpan.FromSeconds(12);

        private readonly IConnector _connector;
        private readonly IEntropySource _entropy;
        private readonly CertificateValidator _validator;
        private readonly SemaphoreSlim _slots = new SemaphoreSlim(MaxParallel);
        private readonly List<Connection> _idle = new List<Connection>();

        public SecureHttpClient(IConnector connector, IEntropySource entropy)
            : this(connector, entropy, null)
        {
        }

        public SecureHttpClient(IConnector connector, IEntropySource entropy, CertificateValidator validator)
        {
            _connector = connector;
            _entropy = entropy;
            _validator = validator;
            Timeout = TimeSpan.FromSeconds(25);
        }

        public TimeSpan Timeout { get; set; }

        public async Task<HttpResponse> SendAsync(HttpRequest request, CancellationToken token)
        {
            if (request.Uri.Scheme != "https") throw new ArgumentException("Only https is supported");
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                limit.CancelAfter(Timeout);
                try
                {
                    await _slots.WaitAsync(limit.Token).ConfigureAwait(false);
                    try
                    {
                        return await SendWithRetryAsync(request, limit.Token).ConfigureAwait(false);
                    }
                    finally
                    {
                        _slots.Release();
                    }
                }
                catch (NetworkException)
                {
                    throw;
                }
                catch (Exception error)
                {
                    token.ThrowIfCancellationRequested();
                    var reason = limit.IsCancellationRequested ? "The server did not answer in time" : error.Message;
                    throw new NetworkException(reason, error);
                }
            }
        }

        private async Task<HttpResponse> SendWithRetryAsync(HttpRequest request, CancellationToken token)
        {
            var reused = TakeIdle(request);
            if (reused != null)
            {
                try
                {
                    return await ExchangeAsync(reused, request, token).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // The server may close an idle connection at any moment. Try once more on a new one.
                    if (token.IsCancellationRequested || reused.Wire.ResponseStarted || !request.CanRepeat) throw;
                }
            }
            var fresh = await OpenAsync(request.Uri, token).ConfigureAwait(false);
            return await ExchangeAsync(fresh, request, token).ConfigureAwait(false);
        }

        private async Task<Connection> OpenAsync(Uri uri, CancellationToken token)
        {
            var raw = await _connector.ConnectAsync(uri.Host, uri.Port, token).ConfigureAwait(false);
            try
            {
                return await Task.Run(() =>
                {
                    using (token.Register(raw.Dispose))
                    {
                        var validator = _validator ??
                                        new CertificateValidator(TrustAnchors.Bundled, () => DateTime.UtcNow);
                        var secure = TlsChannel.Open(raw, uri.Host, validator, _entropy);
                        return new Connection(KeyOf(uri), raw, new HttpWire(secure));
                    }
                }, token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                raw.Dispose();
                throw;
            }
        }

        private async Task<HttpResponse> ExchangeAsync(Connection connection, HttpRequest request,
            CancellationToken token)
        {
            try
            {
                var response = await Task.Run(() =>
                {
                    // Closing the socket is the only way to interrupt a blocking read.
                    using (token.Register(connection.Raw.Dispose))
                    {
                        connection.Wire.Write(request);
                        return connection.Wire.Read(request.Method);
                    }
                }, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();

                if (connection.Wire.CanReuse) ReturnIdle(connection);
                else connection.Raw.Dispose();
                return response;
            }
            catch (Exception)
            {
                connection.Raw.Dispose();
                throw;
            }
        }

        private Connection TakeIdle(HttpRequest request)
        {
            var key = KeyOf(request.Uri);
            var limit = request.CanRepeat ? IdleLimit : FreshLimit;
            var now = DateTime.UtcNow;
            lock (_idle)
            {
                for (var i = _idle.Count - 1; i >= 0; i--)
                {
                    var connection = _idle[i];
                    var age = now - connection.IdleSince;
                    if (age > IdleLimit || age < TimeSpan.Zero)
                    {
                        _idle.RemoveAt(i);
                        connection.Raw.Dispose();
                    }
                    else if (connection.Key == key && age <= limit)
                    {
                        _idle.RemoveAt(i);
                        return connection;
                    }
                }
            }
            return null;
        }

        private void ReturnIdle(Connection connection)
        {
            connection.IdleSince = DateTime.UtcNow;
            lock (_idle) _idle.Add(connection);
        }

        /// <summary>Sockets do not survive suspension, so the app drops them beforehand.</summary>
        public void CloseIdle()
        {
            lock (_idle)
            {
                foreach (var connection in _idle) connection.Raw.Dispose();
                _idle.Clear();
            }
        }

        public void Dispose()
        {
            CloseIdle();
        }

        private static string KeyOf(Uri uri)
        {
            return uri.Host + ":" + uri.Port;
        }

        private sealed class Connection
        {
            public Connection(string key, Stream raw, HttpWire wire)
            {
                Key = key;
                Raw = raw;
                Wire = wire;
            }

            public string Key { get; private set; }
            public Stream Raw { get; private set; }
            public HttpWire Wire { get; private set; }
            public DateTime IdleSince { get; set; }
        }
    }
}
