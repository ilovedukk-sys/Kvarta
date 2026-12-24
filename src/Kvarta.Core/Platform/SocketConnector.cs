using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Net;
using Windows.Networking;
using Windows.Networking.Sockets;

namespace Kvarta.Core.Platform
{
    public sealed class SocketConnector : IConnector
    {
        public async Task<Stream> ConnectAsync(string host, int port, CancellationToken token)
        {
            var socket = new StreamSocket();
            try
            {
                socket.Control.NoDelay = true;
                await socket.ConnectAsync(new HostName(host), port.ToString(), SocketProtectionLevel.PlainSocket)
                    .AsTask(token).ConfigureAwait(false);
                return new SocketStream(socket);
            }
            catch (Exception)
            {
                socket.Dispose();
                throw;
            }
        }
    }

    /// <summary>Joins the two halves of a socket into one stream.</summary>
    internal sealed class SocketStream : Stream
    {
        private readonly StreamSocket _socket;
        private readonly Stream _input;
        private readonly Stream _output;

        public SocketStream(StreamSocket socket)
        {
            _socket = socket;
            _input = socket.InputStream.AsStreamForRead();
            _output = socket.OutputStream.AsStreamForWrite(0);
        }

        public override bool CanRead
        {
            get { return true; }
        }

        public override bool CanWrite
        {
            get { return true; }
        }

        public override bool CanSeek
        {
            get { return false; }
        }

        public override long Length
        {
            get { throw new NotSupportedException(); }
        }

        public override long Position
        {
            get { throw new NotSupportedException(); }
            set { throw new NotSupportedException(); }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _input.Read(buffer, offset, count);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            _output.Write(buffer, offset, count);
        }

        public override void Flush()
        {
            _output.Flush();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            // Only the socket: disposing the streams would try to flush a dead connection.
            if (disposing) _socket.Dispose();
            base.Dispose(disposing);
        }
    }
}
