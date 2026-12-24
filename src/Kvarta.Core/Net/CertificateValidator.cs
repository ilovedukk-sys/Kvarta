using System;
using System.Collections;
using System.Collections.Generic;
using Org.BouncyCastle.Asn1.X509;
using Org.BouncyCastle.X509;

namespace Kvarta.Core.Net
{
    /// <summary>
    /// Checks the server chain: host name, dates, key usage, signatures and a path to a bundled root.
    /// BouncyCastle does none of this on its own.
    /// </summary>
    public sealed class CertificateValidator
    {
        private const int MaxPathLength = 6;
        private const int DnsNameTag = 2;
        private const int KeyCertSignBit = 5;

        private readonly IList<X509Certificate> _anchors;
        private readonly Func<DateTime> _utcNow;

        public CertificateValidator(IList<X509Certificate> anchors, Func<DateTime> utcNow)
        {
            _anchors = anchors;
            _utcNow = utcNow;
        }

        public void Validate(IList<X509Certificate> chain, string host)
        {
            if (chain == null || chain.Count == 0) throw Reject("The server sent no certificate");

            var leaf = chain[0];
            CheckHost(leaf, host);
            CheckServerUsage(leaf);

            var current = leaf;
            for (var depth = 0; depth < MaxPathLength; depth++)
            {
                CheckDates(current);
                CheckSignatureAlgorithm(current);
                if (IsIssuedByAnchor(current)) return;

                var issuer = FindIssuer(chain, current, depth);
                if (issuer == null) throw Reject("The certificate chain does not lead to a trusted root");
                current = issuer;
            }
            throw Reject("The certificate chain is too long");
        }

        private bool IsIssuedByAnchor(X509Certificate certificate)
        {
            foreach (var anchor in _anchors)
            {
                if (anchor.SubjectDN.Equivalent(certificate.IssuerDN) &&
                    IsWithinDates(anchor) && IsSignedBy(certificate, anchor))
                {
                    return true;
                }
            }
            return false;
        }

        private static X509Certificate FindIssuer(IList<X509Certificate> chain, X509Certificate certificate, int depth)
        {
            for (var i = 1; i < chain.Count; i++)
            {
                var candidate = chain[i];
                if (candidate.SubjectDN.Equivalent(certificate.IssuerDN) &&
                    !candidate.Equals(certificate) &&
                    CanIssue(candidate, depth) && IsSignedBy(certificate, candidate))
                {
                    return candidate;
                }
            }
            return null;
        }

        private static bool CanIssue(X509Certificate certificate, int intermediatesBelow)
        {
            // -1: not a CA. Otherwise the number of further intermediates allowed below it.
            var allowed = certificate.GetBasicConstraints();
            if (allowed < 0 || allowed < intermediatesBelow) return false;
            var usage = certificate.GetKeyUsage();
            return usage == null || (usage.Length > KeyCertSignBit && usage[KeyCertSignBit]);
        }

        private static bool IsSignedBy(X509Certificate certificate, X509Certificate issuer)
        {
            try
            {
                certificate.Verify(issuer.GetPublicKey());
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private bool IsWithinDates(X509Certificate certificate)
        {
            var now = _utcNow();
            return now >= certificate.NotBefore && now <= certificate.NotAfter;
        }

        private void CheckDates(X509Certificate certificate)
        {
            if (!IsWithinDates(certificate))
            {
                throw new CertificateException("The certificate dates do not match the phone clock", true);
            }
        }

        private static void CheckSignatureAlgorithm(X509Certificate certificate)
        {
            var name = certificate.SigAlgName.ToUpperInvariant();
            if (name.Contains("MD5") || name.Contains("MD2") || name.Contains("SHA-1") || name.Contains("SHA1"))
            {
                throw Reject("The certificate uses a weak signature");
            }
        }

        private static void CheckServerUsage(X509Certificate leaf)
        {
            var usages = leaf.GetExtendedKeyUsage();
            if (usages == null) return;
            foreach (var usage in usages)
            {
                if (usage.ToString() == KeyPurposeID.IdKPServerAuth.Id ||
                    usage.ToString() == KeyPurposeID.AnyExtendedKeyUsage.Id)
                {
                    return;
                }
            }
            throw Reject("The certificate is not meant for a server");
        }

        private static void CheckHost(X509Certificate leaf, string host)
        {
            var names = leaf.GetSubjectAlternativeNames();
            if (names != null)
            {
                foreach (IList entry in names)
                {
                    if (Convert.ToInt32(entry[0]) == DnsNameTag && MatchesHost((string)entry[1], host)) return;
                }
            }
            throw Reject("The certificate belongs to another server, not to " + host);
        }

        /// <summary>A wildcard replaces exactly one leftmost label, as in RFC 6125.</summary>
        public static bool MatchesHost(string pattern, string host)
        {
            if (string.Equals(pattern, host, StringComparison.OrdinalIgnoreCase)) return true;
            if (!pattern.StartsWith("*.", StringComparison.Ordinal)) return false;
            var suffix = pattern.Substring(1);
            if (suffix.IndexOf('.', 1) < 0) return false;
            var firstDot = host.IndexOf('.');
            return firstDot > 0 &&
                   string.Equals(host.Substring(firstDot), suffix, StringComparison.OrdinalIgnoreCase);
        }

        private static CertificateException Reject(string message)
        {
            return new CertificateException(message, false);
        }
    }
}
