using System;
using Kvarta.Core.Net;
using Windows.Security.Cryptography;

namespace Kvarta.Core.Platform
{
    public sealed class SystemEntropy : IEntropySource
    {
        public void Fill(byte[] buffer)
        {
            if (buffer.Length == 0) return;
            byte[] random;
            CryptographicBuffer.CopyToByteArray(CryptographicBuffer.GenerateRandom((uint)buffer.Length), out random);
            Array.Copy(random, buffer, buffer.Length);
        }
    }
}
