using System;
using System.Text;
using Kvarta.Core.Net;
using Newtonsoft.Json.Linq;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace Kvarta.Core.Pairing
{
    /// <summary>
    /// Opens the message sent over Wi-Fi. It is encrypted with a one-time code that only
    /// the phone screen shows: PBKDF2-SHA256, then AES-256-GCM.
    /// </summary>
    public static class PairingBox
    {
        public const int Iterations = 50000;

        // No 0/O and 1/I/L, so the code is easy to copy from the screen.
        private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        private const int CodeLength = 10;

        public static string NewCode(IEntropySource entropy)
        {
            var code = new StringBuilder();
            var buffer = new byte[1];
            var limit = 256 - 256 % Alphabet.Length;
            while (code.Length < CodeLength)
            {
                entropy.Fill(buffer);
                if (buffer[0] < limit) code.Append(Alphabet[buffer[0] % Alphabet.Length]);
            }
            return code.ToString();
        }

        /// <summary>Null when the code is wrong or the message is damaged.</summary>
        public static string Open(string message, string code)
        {
            try
            {
                var json = JObject.Parse(message);
                var salt = Convert.FromBase64String((string)json["salt"]);
                var nonce = Convert.FromBase64String((string)json["iv"]);
                var data = Convert.FromBase64String((string)json["data"]);
                if (salt.Length < 16 || nonce.Length != 12) return null;

                var generator = new Pkcs5S2ParametersGenerator(new Sha256Digest());
                generator.Init(Encoding.UTF8.GetBytes(code), salt, Iterations);
                var key = (KeyParameter)generator.GenerateDerivedMacParameters(256);

                var cipher = new GcmBlockCipher(new AesEngine());
                cipher.Init(false, new AeadParameters(key, 128, nonce));
                var plain = new byte[cipher.GetOutputSize(data.Length)];
                var length = cipher.ProcessBytes(data, 0, data.Length, plain, 0);
                length += cipher.DoFinal(plain, length);
                return Encoding.UTF8.GetString(plain, 0, length);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
