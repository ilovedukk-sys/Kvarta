using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Auth;
using Kvarta.Core.Net;
using Newtonsoft.Json;

namespace Kvarta.Core.Api
{
    /// <summary>The parts of the Spotify Web API the app needs, as available to Personal-tier apps.</summary>
    public sealed class SpotifyClient
    {
        public const int PageSize = 50;
        public const int SearchPageSize = 10;
        public const int ArtistAlbumsPageSize = 10;

        private const string Root = "https://api.spotify.com/v1";
        private const string Episodes = "additional_types=track,episode";
        private static readonly TimeSpan LongestPatience = TimeSpan.FromSeconds(4);

        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            DateParseHandling = DateParseHandling.None,
            NullValueHandling = NullValueHandling.Ignore
        };

        private readonly IHttpClient _http;
        private readonly AuthService _auth;
        private readonly Func<DateTime> _utcNow;
        private readonly Func<TimeSpan, CancellationToken, Task> _delay;
        private DateTime _quietUntil = DateTime.MinValue;

        public SpotifyClient(IHttpClient http, AuthService auth, Func<DateTime> utcNow = null,
            Func<TimeSpan, CancellationToken, Task> delay = null)
        {
            _http = http;
            _auth = auth;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _delay = delay ?? Task.Delay;
        }

        // Library ------------------------------------------------------------

        public Task<UserProfile> GetMeAsync(CancellationToken token)
        {
            return GetAsync<UserProfile>("/me", token);
        }

        public async Task<Page<Playlist>> GetPlaylistsAsync(int offset, CancellationToken token)
        {
            var page = await GetAsync<Page<Playlist>>("/me/playlists?limit=" + PageSize + "&offset=" + offset, token)
                .ConfigureAwait(false);
            return Clean(page, p => p != null && p.Id != null);
        }

        public async Task<Page<Album>> GetSavedAlbumsAsync(int offset, CancellationToken token)
        {
            var page = await GetAsync<Page<SavedAlbum>>("/me/albums?limit=" + PageSize + "&offset=" + offset, token)
                .ConfigureAwait(false);
            return Map(page, s => s == null ? null : s.Album);
        }

        public async Task<Page<Track>> GetSavedTracksAsync(int offset, CancellationToken token)
        {
            var page = await GetAsync<Page<SavedTrack>>("/me/tracks?limit=" + PageSize + "&offset=" + offset, token)
                .ConfigureAwait(false);
            return Map(page, s => s == null ? null : s.Track);
        }

        public async Task<Page<Artist>> GetFollowedArtistsAsync(string after, CancellationToken token)
        {
            var path = "/me/following?type=artist&limit=" + PageSize;
            if (after != null) path += "&after=" + Uri.EscapeDataString(after);
            return Clean((await GetAsync<FollowedArtists>(path, token).ConfigureAwait(false)).Artists, a => a != null);
        }

        public Task SaveAsync(string uri, bool saved, CancellationToken token)
        {
            return SendAsync(saved ? "PUT" : "DELETE", "/me/library?uris=" + Uri.EscapeDataString(uri), null, token);
        }

        public async Task<bool> IsSavedAsync(string uri, CancellationToken token)
        {
            var flags = await GetAsync<List<bool>>("/me/library/contains?uris=" + Uri.EscapeDataString(uri), token)
                .ConfigureAwait(false);
            return flags.Count > 0 && flags[0];
        }

        // Catalog ------------------------------------------------------------

        public Task<Album> GetAlbumAsync(string id, CancellationToken token)
        {
            return GetAsync<Album>("/albums/" + Uri.EscapeDataString(id), token);
        }

        public async Task<Page<Track>> GetAlbumTracksAsync(string id, int offset, CancellationToken token)
        {
            var page = await GetAsync<Page<Track>>(
                "/albums/" + Uri.EscapeDataString(id) + "/tracks?limit=" + PageSize + "&offset=" + offset, token)
                .ConfigureAwait(false);
            return Clean(page, t => t != null);
        }

        public Task<Artist> GetArtistAsync(string id, CancellationToken token)
        {
            return GetAsync<Artist>("/artists/" + Uri.EscapeDataString(id), token);
        }

        public async Task<Page<Album>> GetArtistAlbumsAsync(string id, string groups, int offset,
            CancellationToken token)
        {
            var page = await GetAsync<Page<Album>>(
                "/artists/" + Uri.EscapeDataString(id) + "/albums?include_groups=" + groups +
                "&limit=" + ArtistAlbumsPageSize + "&offset=" + offset, token).ConfigureAwait(false);
            return Clean(page, a => a != null);
        }

        public Task<Playlist> GetPlaylistAsync(string id, CancellationToken token)
        {
            return GetAsync<Playlist>(
                "/playlists/" + Uri.EscapeDataString(id) +
                "?fields=id,name,uri,description,images,owner(id,display_name),items(total)", token);
        }

        public async Task<Page<Track>> GetPlaylistTracksAsync(string id, int offset, CancellationToken token)
        {
            var page = await GetAsync<Page<PlaylistEntry>>(
                "/playlists/" + Uri.EscapeDataString(id) + "/items?limit=" + PageSize + "&offset=" + offset +
                "&" + Episodes, token).ConfigureAwait(false);
            return Map(page, e => e == null ? null : e.Item);
        }

        /// <param name="types">Comma-separated: track, artist, album, playlist.</param>
        public async Task<SearchResults> SearchAsync(string text, string types, int offset, CancellationToken token)
        {
            var found = await GetAsync<SearchResults>(
                "/search?q=" + Uri.EscapeDataString(text) + "&type=" + types + "&limit=" + SearchPageSize +
                "&offset=" + offset, token).ConfigureAwait(false);
            found.Tracks = Clean(found.Tracks, t => t != null);
            found.Artists = Clean(found.Artists, a => a != null);
            found.Albums = Clean(found.Albums, a => a != null);
            found.Playlists = Clean(found.Playlists, p => p != null && p.Id != null);
            return found;
        }

        // Player -------------------------------------------------------------

        /// <summary>Null when nothing has been played recently on any device.</summary>
        public Task<PlaybackState> GetPlaybackAsync(CancellationToken token)
        {
            return GetAsync<PlaybackState>("/me/player?" + Episodes, token);
        }

        public async Task<List<Device>> GetDevicesAsync(CancellationToken token)
        {
            var list = await GetAsync<DeviceList>("/me/player/devices", token).ConfigureAwait(false);
            return list.Devices.Where(d => d != null).ToList();
        }

        public Task<PlayQueue> GetQueueAsync(CancellationToken token)
        {
            return GetAsync<PlayQueue>("/me/player/queue", token);
        }

        public async Task<List<PlayedTrack>> GetRecentAsync(CancellationToken token)
        {
            var page = await GetAsync<Page<PlayedTrack>>("/me/player/recently-played?limit=" + PageSize, token)
                .ConfigureAwait(false);
            return page.Items.Where(p => p != null && p.Track != null).ToList();
        }

        public Task PlayContextAsync(string contextUri, string startUri, string deviceId, CancellationToken token)
        {
            var body = new Dictionary<string, object> { { "context_uri", contextUri } };
            if (startUri != null) body["offset"] = new Dictionary<string, object> { { "uri", startUri } };
            return PlayerAsync("PUT", "/play", null, deviceId, body, token);
        }

        /// <summary>Starts an album or a playlist from the given place in it.</summary>
        public Task PlayContextAtAsync(string contextUri, int position, string deviceId, CancellationToken token)
        {
            var body = new Dictionary<string, object>
            {
                { "context_uri", contextUri },
                { "offset", new Dictionary<string, object> { { "position", position } } }
            };
            return PlayerAsync("PUT", "/play", null, deviceId, body, token);
        }

        public Task PlayTracksAsync(IList<string> uris, int start, string deviceId, CancellationToken token)
        {
            var body = new Dictionary<string, object>
            {
                { "uris", uris },
                { "offset", new Dictionary<string, object> { { "position", start } } }
            };
            return PlayerAsync("PUT", "/play", null, deviceId, body, token);
        }

        public Task ResumeAsync(string deviceId, CancellationToken token)
        {
            return PlayerAsync("PUT", "/play", null, deviceId, null, token);
        }

        public Task PauseAsync(CancellationToken token)
        {
            return PlayerAsync("PUT", "/pause", null, null, null, token);
        }

        public Task NextAsync(CancellationToken token)
        {
            return PlayerAsync("POST", "/next", null, null, null, token);
        }

        public Task PreviousAsync(CancellationToken token)
        {
            return PlayerAsync("POST", "/previous", null, null, null, token);
        }

        public Task SeekAsync(int positionMs, CancellationToken token)
        {
            return PlayerAsync("PUT", "/seek", "position_ms=" + positionMs, null, null, token);
        }

        public Task SetShuffleAsync(bool on, CancellationToken token)
        {
            return PlayerAsync("PUT", "/shuffle", "state=" + (on ? "true" : "false"), null, null, token);
        }

        /// <param name="mode">off, context or track.</param>
        public Task SetRepeatAsync(string mode, CancellationToken token)
        {
            return PlayerAsync("PUT", "/repeat", "state=" + mode, null, null, token);
        }

        public Task SetVolumeAsync(int percent, CancellationToken token)
        {
            return PlayerAsync("PUT", "/volume", "volume_percent=" + percent, null, null, token);
        }

        public Task EnqueueAsync(string uri, string deviceId, CancellationToken token)
        {
            return PlayerAsync("POST", "/queue", "uri=" + Uri.EscapeDataString(uri), deviceId, null, token);
        }

        public Task TransferAsync(string deviceId, bool play, CancellationToken token)
        {
            var body = new Dictionary<string, object> { { "device_ids", new[] { deviceId } }, { "play", play } };
            return PlayerAsync("PUT", "", null, null, body, token);
        }

        private Task PlayerAsync(string method, string path, string query, string deviceId, object body,
            CancellationToken token)
        {
            if (deviceId != null)
            {
                query = (query == null ? "" : query + "&") + "device_id=" + Uri.EscapeDataString(deviceId);
            }
            return SendAsync(method, "/me/player" + path + (query == null ? "" : "?" + query), body, token);
        }

        // Transport ----------------------------------------------------------

        private async Task<T> GetAsync<T>(string path, CancellationToken token)
        {
            var response = await SendAsync("GET", path, null, token).ConfigureAwait(false);
            // Decoding a long page on the UI thread would drop frames.
            return await Task.Run(() => JsonConvert.DeserializeObject<T>(response.Text, Json), token)
                .ConfigureAwait(false);
        }

        private async Task<HttpResponse> SendAsync(string method, string path, object body, CancellationToken token)
        {
            string rejected = null;
            var retried = false;
            while (true)
            {
                var wait = _quietUntil - _utcNow();
                if (wait > TimeSpan.Zero)
                {
                    throw new ApiException(ApiError.TooManyRequests, 429, "Too many requests", wait);
                }

                var access = await _auth.GetAccessTokenAsync(rejected, token).ConfigureAwait(false);
                var request = new HttpRequest(method, new Uri(Root + path));
                request.Headers["Authorization"] = "Bearer " + access;
                if (body != null) request.SetBody(JsonConvert.SerializeObject(body), "application/json");

                var response = await _http.SendAsync(request, token).ConfigureAwait(false);
                if (response.IsSuccess) return response;

                if (response.Status == 401 && rejected == null)
                {
                    rejected = access;
                    continue;
                }

                var error = ApiException.From(response);
                if (!retried && ShouldRetry(method, error))
                {
                    retried = true;
                    var pause = error.RetryAfter > TimeSpan.Zero ? error.RetryAfter : TimeSpan.FromMilliseconds(700);
                    await _delay(pause, token).ConfigureAwait(false);
                    continue;
                }
                if (error.Error == ApiError.TooManyRequests) _quietUntil = _utcNow() + error.RetryAfter;
                throw error;
            }
        }

        private static bool ShouldRetry(string method, ApiException error)
        {
            if (error.Error == ApiError.TooManyRequests) return error.RetryAfter <= LongestPatience;
            return error.Error == ApiError.ServerTrouble && method == "GET";
        }

        private static Page<T> Clean<T>(Page<T> page, Func<T, bool> keep)
        {
            if (page == null) return new Page<T>();
            page.Items = (page.Items ?? new List<T>()).Where(keep).ToList();
            return page;
        }

        private static Page<TOut> Map<TIn, TOut>(Page<TIn> page, Func<TIn, TOut> convert) where TOut : class
        {
            return new Page<TOut>
            {
                Items = page.Items.Select(convert).Where(item => item != null).ToList(),
                Total = page.Total,
                Offset = page.Offset,
                Next = page.Next
            };
        }
    }
}
