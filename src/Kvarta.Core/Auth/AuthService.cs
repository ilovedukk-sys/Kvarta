using System;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Kvarta.Core.Net;
using Newtonsoft.Json.Linq;

namespace Kvarta.Core.Auth
{
    /// <summary>Hands out access tokens and renews them with the refresh token (PKCE, no client secret).</summary>
    public sealed class AuthService
    {
        private static readonly Uri TokenUri = new Uri("https://accounts.spotify.com/api/token");
        private static readonly TimeSpan SafetyMargin = TimeSpan.FromMinutes(2);

        private readonly IHttpClient _http;
        private readonly ITokenStore _store;
        private readonly Func<DateTime> _utcNow;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1);

        public AuthService(IHttpClient http, ITokenStore store, Func<DateTime> utcNow = null)
        {
            _http = http;
            _store = store;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        /// <summary>Raised when Spotify no longer accepts the saved sign-in.</summary>
        public event EventHandler SignedOut;

        public bool IsSignedIn
        {
            get { return _store.Load() != null; }
        }

        public DateTime? SignInExpiresUtc
        {
            get
            {
                var tokens = _store.Load();
                return tokens == null ? (DateTime?)null : tokens.SignInExpiresUtc;
            }
        }

        public void SignIn(string clientId, string refreshToken, DateTime signedInUtc)
        {
            _store.Save(new TokenSet
            {
                ClientId = clientId,
                RefreshToken = refreshToken,
                SignedInUtc = signedInUtc
            });
        }

        public void SignOut()
        {
            _store.Clear();
        }

        /// <param name="rejected">The token the API has just refused, if any.</param>
        public async Task<string> GetAccessTokenAsync(string rejected, CancellationToken token)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                // Read the store every time: the background task may have renewed the tokens.
                var tokens = _store.Load();
                if (tokens == null) throw new SignedOutException();
                if (tokens.HasFreshAccess(_utcNow()) && tokens.AccessToken != rejected) return tokens.AccessToken;
                return await RenewAsync(tokens, token).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<string> RenewAsync(TokenSet tokens, CancellationToken token)
        {
            while (true)
            {
                var response = await RequestAsync(tokens, token).ConfigureAwait(false);
                if (response.IsSuccess) return Accept(tokens, response);

                if (ReadError(response) != "invalid_grant") throw ApiException.From(response);

                // Another process could have used this refresh token a moment ago and saved the next one.
                var latest = _store.Load();
                if (latest == null) throw new SignedOutException();
                if (latest.RefreshToken == tokens.RefreshToken)
                {
                    _store.Clear();
                    var handler = SignedOut;
                    if (handler != null) handler(this, EventArgs.Empty);
                    throw new SignedOutException();
                }
                if (latest.HasFreshAccess(_utcNow())) return latest.AccessToken;
                tokens = latest;
            }
        }

        private Task<HttpResponse> RequestAsync(TokenSet tokens, CancellationToken token)
        {
            var request = new HttpRequest("POST", TokenUri);
            request.SetBody(
                "grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(tokens.RefreshToken) +
                "&client_id=" + Uri.EscapeDataString(tokens.ClientId),
                "application/x-www-form-urlencoded");
            return _http.SendAsync(request, token);
        }

        private string Accept(TokenSet tokens, HttpResponse response)
        {
            var json = JObject.Parse(response.Text);
            var lifetime = TimeSpan.FromSeconds((int?)json["expires_in"] ?? 3600);
            tokens.AccessToken = (string)json["access_token"];
            tokens.AccessExpiresUtc = _utcNow() + lifetime - SafetyMargin;
            var next = (string)json["refresh_token"];
            if (!string.IsNullOrEmpty(next)) tokens.RefreshToken = next;
            _store.Save(tokens);
            return tokens.AccessToken;
        }

        private static string ReadError(HttpResponse response)
        {
            try
            {
                return (string)JObject.Parse(response.Text)["error"];
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
