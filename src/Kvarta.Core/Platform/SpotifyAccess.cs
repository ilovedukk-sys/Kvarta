using System;
using Kvarta.Core.Api;
using Kvarta.Core.Auth;
using Kvarta.Core.Net;

namespace Kvarta.Core.Platform
{
    /// <summary>Everything needed to talk to Spotify, wired for the phone. Used by the app and its background task.</summary>
    public sealed class SpotifyAccess
    {
        public SpotifyAccess()
        {
            Http = new SecureHttpClient(new SocketConnector(), new SystemEntropy());
            Auth = new AuthService(Http, new VaultTokenStore());
            Client = new SpotifyClient(Http, Auth);
        }

        public SecureHttpClient Http { get; private set; }
        public AuthService Auth { get; private set; }
        public SpotifyClient Client { get; private set; }
    }
}
