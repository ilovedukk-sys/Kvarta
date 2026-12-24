using System;
using Kvarta.Core.Api;
using Kvarta.Core.Net;
using Windows.ApplicationModel.Resources;

namespace Kvarta.Common
{
    /// <summary>Localized strings used from code.</summary>
    public static class Texts
    {
        private static readonly ResourceLoader Loader = ResourceLoader.GetForViewIndependentUse();

        public static string Get(string key)
        {
            return Loader.GetString(key);
        }

        public static string Format(string key, params object[] values)
        {
            return string.Format(Get(key), values);
        }

        /// <summary>12 песен, 1 песня, 3 песни.</summary>
        public static string Songs(int count)
        {
            return Format("Songs" + PluralForm(count), count);
        }

        private static string PluralForm(int count)
        {
            var tens = count % 100;
            var ones = count % 10;
            if (Get("PluralRule") == "ru")
            {
                if (ones == 1 && tens != 11) return "One";
                return ones >= 2 && ones <= 4 && (tens < 12 || tens > 14) ? "Few" : "Many";
            }
            return count == 1 ? "One" : "Many";
        }

        public static string Explain(Exception error)
        {
            var certificate = error as CertificateException;
            if (certificate != null) return Get(certificate.ClockSuspect ? "ErrorClock" : "ErrorCertificate");
            if (error is NetworkException) return Get("ErrorNetwork");

            var api = error as ApiException;
            if (api == null) return Format("ErrorOther", error.Message);
            switch (api.Error)
            {
                case ApiError.PremiumRequired: return Get("ErrorPremium");
                case ApiError.NoActiveDevice: return Get("ErrorNoDevice");
                case ApiError.NotAllowed: return Get("ErrorNotAllowed");
                case ApiError.NotFound: return Get("ErrorNotFound");
                case ApiError.ServerTrouble: return Get("ErrorServer");
                case ApiError.TooManyRequests:
                    return Format("ErrorTooMany", Math.Max(1, (int)Math.Ceiling(api.RetryAfter.TotalMinutes)));
                default: return Format("ErrorOther", api.Message);
            }
        }
    }
}
