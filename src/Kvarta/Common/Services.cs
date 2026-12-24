using System;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Kvarta.Core.Auth;
using Kvarta.Core.Library;
using Kvarta.Core.Net;
using Kvarta.Core.Pairing;
using Kvarta.Core.Platform;
using Kvarta.Core.Playback;

namespace Kvarta.Common
{
    /// <summary>The app's long-lived objects. Created on the UI thread at start.</summary>
    public static class Services
    {
        public static SecureHttpClient Http { get; private set; }
        public static AuthService Auth { get; private set; }
        public static SpotifyClient Client { get; private set; }
        public static PlayerService Player { get; private set; }
        public static LibraryService Library { get; private set; }
        public static PinService Pins { get; private set; }

        public static void Create()
        {
            var access = new SpotifyAccess();
            Http = access.Http;
            Auth = access.Auth;
            Client = access.Client;
            Player = new PlayerService(Client) { PreferredDeviceId = Settings.LastDeviceId };
            Library = new LibraryService(Client, new LocalFiles("cache"));
            Pins = new PinService(new LocalFiles("data"));
        }

        public static void SignIn(PairingData data)
        {
            Auth.SignIn(data.ClientId, data.RefreshToken, data.SignedInUtc);
        }

        public static async Task ForgetUserAsync()
        {
            Player.Stop();
            LockScreenRemote.Stop();
            Auth.SignOut();
            Settings.LastDeviceId = null;
            LiveTile.Clear();
            await Library.ClearAsync();
            await Pins.ClearAsync();
        }
    }
}
