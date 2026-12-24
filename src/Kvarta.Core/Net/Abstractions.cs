using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Kvarta.Core.Net
{
    /// <summary>Opens a raw TCP connection. The phone uses StreamSocket, the tests use TcpClient.</summary>
    public interface IConnector
    {
        Task<Stream> ConnectAsync(string host, int port, CancellationToken token);
    }

    /// <summary>Cryptographically strong random bytes supplied by the operating system.</summary>
    public interface IEntropySource
    {
        void Fill(byte[] buffer);
    }

    public interface IHttpClient
    {
        Task<HttpResponse> SendAsync(HttpRequest request, CancellationToken token);
    }

    /// <summary>The server could not be reached or the connection was lost.</summary>
    public class NetworkException : Exception
    {
        public NetworkException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>The server certificate was rejected.</summary>
    public class CertificateException : NetworkException
    {
        public CertificateException(string message, bool clockSuspect) : base(message, null)
        {
            ClockSuspect = clockSuspect;
        }

        /// <summary>True when the certificate dates do not fit the phone clock, which is most often simply wrong.</summary>
        public bool ClockSuspect { get; private set; }
    }
}
