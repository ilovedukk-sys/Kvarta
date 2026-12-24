using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Org.BouncyCastle.X509;

namespace Kvarta.Core.Net
{
    /// <summary>
    /// Root certificates shipped with the app. The phone's own store no longer receives updates,
    /// so the roots Spotify may use are kept here (Resources/roots.pem).
    /// </summary>
    public static class TrustAnchors
    {
        private const string ResourceName = "Kvarta.Core.roots.pem";
        private static readonly Lazy<IList<X509Certificate>> Cached =
            new Lazy<IList<X509Certificate>>(LoadBundled);

        public static IList<X509Certificate> Bundled
        {
            get { return Cached.Value; }
        }

        public static IList<X509Certificate> Parse(string pem)
        {
            const string begin = "-----BEGIN CERTIFICATE-----";
            const string end = "-----END CERTIFICATE-----";
            var parser = new X509CertificateParser();
            var result = new List<X509Certificate>();
            var position = 0;
            while (true)
            {
                var from = pem.IndexOf(begin, position, StringComparison.Ordinal);
                if (from < 0) return result;
                from += begin.Length;
                var to = pem.IndexOf(end, from, StringComparison.Ordinal);
                if (to < 0) return result;
                var base64 = pem.Substring(from, to - from).Replace("\r", "").Replace("\n", "");
                result.Add(parser.ReadCertificate(Convert.FromBase64String(base64)));
                position = to + end.Length;
            }
        }

        private static IList<X509Certificate> LoadBundled()
        {
            var assembly = typeof(TrustAnchors).GetTypeInfo().Assembly;
            using (var stream = assembly.GetManifestResourceStream(ResourceName))
            using (var reader = new StreamReader(stream))
            {
                return Parse(reader.ReadToEnd());
            }
        }
    }
}
