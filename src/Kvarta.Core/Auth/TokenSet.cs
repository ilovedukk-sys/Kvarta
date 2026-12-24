using System;

namespace Kvarta.Core.Auth
{
    public sealed class TokenSet
    {
        /// <summary>Spotify ends a refresh token six months after the sign-in, however often it is used.</summary>
        public static readonly TimeSpan SignInLifetime = TimeSpan.FromDays(180);

        public string ClientId { get; set; }
        public string RefreshToken { get; set; }
        public DateTime SignedInUtc { get; set; }
        public string AccessToken { get; set; }
        public DateTime AccessExpiresUtc { get; set; }

        public DateTime SignInExpiresUtc
        {
            get { return SignedInUtc + SignInLifetime; }
        }

        public bool HasFreshAccess(DateTime utcNow)
        {
            return !string.IsNullOrEmpty(AccessToken) && AccessExpiresUtc > utcNow;
        }
    }

    /// <summary>Keeps the tokens. The app and its background task share one store.</summary>
    public interface ITokenStore
    {
        TokenSet Load();
        void Save(TokenSet tokens);
        void Clear();
    }

    /// <summary>The user has to sign in again.</summary>
    public sealed class SignedOutException : Exception
    {
        public SignedOutException() : base("Sign-in is required") { }
    }
}
