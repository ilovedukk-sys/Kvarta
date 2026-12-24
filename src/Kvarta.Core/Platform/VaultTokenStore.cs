using System;
using System.Linq;
using Kvarta.Core.Auth;
using Windows.Security.Credentials;
using Windows.Storage;

namespace Kvarta.Core.Platform
{
    /// <summary>
    /// The refresh token lives in the system credential vault. The access token, valid for an hour,
    /// is kept in the app settings so that the background task does not have to renew it again.
    /// </summary>
    public sealed class VaultTokenStore : ITokenStore
    {
        private const string Resource = "kvarta";
        private const string AccessKey = "access";
        private const string AccessExpiresKey = "accessExpires";
        private const string SignedInKey = "signedIn";

        private readonly PasswordVault _vault = new PasswordVault();

        private static ApplicationDataContainer Settings
        {
            get { return ApplicationData.Current.LocalSettings; }
        }

        public TokenSet Load()
        {
            var credential = Find();
            if (credential == null) return null;
            credential.RetrievePassword();
            return new TokenSet
            {
                ClientId = credential.UserName,
                RefreshToken = credential.Password,
                SignedInUtc = ReadTime(SignedInKey),
                AccessToken = Settings.Values[AccessKey] as string,
                AccessExpiresUtc = ReadTime(AccessExpiresKey)
            };
        }

        public void Save(TokenSet tokens)
        {
            var current = Find();
            if (current != null)
            {
                current.RetrievePassword();
                if (current.UserName != tokens.ClientId || current.Password != tokens.RefreshToken) _vault.Remove(current);
            }
            _vault.Add(new PasswordCredential(Resource, tokens.ClientId, tokens.RefreshToken));
            Settings.Values[SignedInKey] = tokens.SignedInUtc.Ticks;
            Settings.Values[AccessKey] = tokens.AccessToken;
            Settings.Values[AccessExpiresKey] = tokens.AccessExpiresUtc.Ticks;
        }

        public void Clear()
        {
            var current = Find();
            if (current != null) _vault.Remove(current);
            Settings.Values.Remove(SignedInKey);
            Settings.Values.Remove(AccessKey);
            Settings.Values.Remove(AccessExpiresKey);
        }

        private PasswordCredential Find()
        {
            // RetrieveAll returns an empty list, while FindAllByResource throws when there is nothing.
            return _vault.RetrieveAll().FirstOrDefault(c => c.Resource == Resource);
        }

        private static DateTime ReadTime(string key)
        {
            var ticks = Settings.Values[key];
            return ticks is long ? new DateTime((long)ticks, DateTimeKind.Utc) : DateTime.MinValue;
        }
    }
}
