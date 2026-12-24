using System;
using System.Globalization;

namespace Kvarta.Core.Pairing
{
    /// <summary>What the computer hands over to the phone, either as a QR code or over Wi-Fi.</summary>
    public sealed class PairingData
    {
        private const string Prefix = "kvarta1";
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public string ClientId { get; private set; }
        public string RefreshToken { get; private set; }
        public DateTime SignedInUtc { get; private set; }

        /// <summary>Format: kvarta1|client id|refresh token|sign-in time in Unix seconds.</summary>
        public static PairingData Parse(string text)
        {
            var parts = (text ?? "").Trim().Split('|');
            long seconds;
            if (parts.Length != 4 || parts[0] != Prefix || !IsToken(parts[1], 32, 32) ||
                !IsToken(parts[2], 20, 1024) ||
                !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out seconds) ||
                seconds > 253402300799L)
            {
                return null;
            }
            return new PairingData
            {
                ClientId = parts[1],
                RefreshToken = parts[2],
                SignedInUtc = Epoch.AddSeconds(seconds)
            };
        }

        private static bool IsToken(string value, int min, int max)
        {
            if (value.Length < min || value.Length > max) return false;
            foreach (var c in value)
            {
                if (c <= ' ' || c > '~') return false;
            }
            return true;
        }
    }
}
