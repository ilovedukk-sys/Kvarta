using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Org.BouncyCastle.Crypto.Tls;
using Org.BouncyCastle.X509;

namespace Kvarta.Core.Net
{
    /// <summary>
    /// TLS 1.2 on top of a plain socket. Windows Phone 8.1 lacks ECDHE-RSA with AES-GCM,
    /// the only TLS 1.2 family accounts.spotify.com still accepts, so the handshake is done in managed code.
    /// All calls block: use them from a background thread.
    /// </summary>
    internal static class TlsChannel
    {
        public static Stream Open(Stream raw, string host, CertificateValidator validator, IEntropySource entropy)
        {
            var client = new Client(host, validator);
            var protocol = new TlsClientProtocol(raw, EntropyGenerator.CreateRandom(entropy));
            try
            {
                protocol.Connect(client);
            }
            catch (Exception)
            {
                // BouncyCastle hides our exception behind a generic alert.
                if (client.Rejection != null) throw client.Rejection;
                throw;
            }
            return protocol.Stream;
        }

        private sealed class Client : DefaultTlsClient
        {
            private readonly string _host;
            private readonly CertificateValidator _validator;

            public Client(string host, CertificateValidator validator)
            {
                _host = host;
                _validator = validator;
            }

            public CertificateException Rejection { get; private set; }

            public override ProtocolVersion MinimumVersion
            {
                get { return ProtocolVersion.TLSv12; }
            }

            public override int[] GetCipherSuites()
            {
                return new[]
                {
                    CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_128_GCM_SHA256,
                    CipherSuite.TLS_ECDHE_RSA_WITH_AES_128_GCM_SHA256,
                    CipherSuite.TLS_ECDHE_ECDSA_WITH_AES_256_GCM_SHA384,
                    CipherSuite.TLS_ECDHE_RSA_WITH_AES_256_GCM_SHA384
                };
            }

            public override IDictionary GetClientExtensions()
            {
                var extensions = TlsExtensionsUtilities.EnsureExtensionsInitialised(base.GetClientExtensions());
                var names = new List<ServerName> { new ServerName(NameType.host_name, _host) };
                TlsExtensionsUtilities.AddServerNameExtension(extensions, new ServerNameList(names));
                return extensions;
            }

            public override TlsAuthentication GetAuthentication()
            {
                return new Authentication(this);
            }

            private void Check(Certificate certificate)
            {
                try
                {
                    var chain = new List<X509Certificate>();
                    foreach (var item in certificate.GetCertificateList()) chain.Add(new X509Certificate(item));
                    _validator.Validate(chain, _host);
                }
                catch (CertificateException error)
                {
                    Rejection = error;
                    throw new TlsFatalAlert(AlertDescription.bad_certificate, error);
                }
            }

            private sealed class Authentication : TlsAuthentication
            {
                private readonly Client _owner;

                public Authentication(Client owner)
                {
                    _owner = owner;
                }

                public void NotifyServerCertificate(Certificate serverCertificate)
                {
                    _owner.Check(serverCertificate);
                }

                public TlsCredentials GetClientCredentials(CertificateRequest certificateRequest)
                {
                    return null;
                }
            }
        }
    }
}
