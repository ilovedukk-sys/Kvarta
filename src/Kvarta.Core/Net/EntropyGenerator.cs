using System;
using Org.BouncyCastle.Crypto.Prng;
using Org.BouncyCastle.Security;

namespace Kvarta.Core.Net
{
    /// <summary>Feeds BouncyCastle with system randomness instead of its own seeding.</summary>
    internal sealed class EntropyGenerator : IRandomGenerator
    {
        private readonly IEntropySource _source;

        private EntropyGenerator(IEntropySource source)
        {
            _source = source;
        }

        public static SecureRandom CreateRandom(IEntropySource source)
        {
            return new SecureRandom(new EntropyGenerator(source));
        }

        public void AddSeedMaterial(byte[] seed) { }

        public void AddSeedMaterial(long seed) { }

        public void NextBytes(byte[] bytes)
        {
            _source.Fill(bytes);
        }

        public void NextBytes(byte[] bytes, int start, int len)
        {
            var part = new byte[len];
            _source.Fill(part);
            Array.Copy(part, 0, bytes, start, len);
        }
    }
}
