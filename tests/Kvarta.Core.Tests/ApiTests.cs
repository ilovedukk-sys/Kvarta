using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Kvarta.Core.Auth;
using Kvarta.Core.Library;
using Kvarta.Core.Net;
using Xunit;

namespace Kvarta.Core.Tests
{
    public class AuthTests
    {
        private readonly ApiBench _bench = new();
        private static readonly CancellationToken None = CancellationToken.None;

        [Fact]
        public async Task Uses_the_saved_token_while_it_is_fresh()
        {
            Assert.Equal("access-1", await _bench.Auth.GetAccessTokenAsync(null, None));
            Assert.Empty(_bench.Http.Requests);
        }

        [Fact]
        public async Task Renews_once_for_parallel_callers_and_keeps_the_new_refresh_token()
        {
            _bench.Clock.Now = _bench.Clock.Now.AddHours(1);
            _bench.Http.Reply(200, "{\"access_token\":\"access-2\",\"expires_in\":3600,\"refresh_token\":\"refresh-2\"}");
            var tokens = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _bench.Auth.GetAccessTokenAsync(null, None)));
            Assert.All(tokens, t => Assert.Equal("access-2", t));
            Assert.Single(_bench.Http.Requests);
            Assert.Equal("grant_type=refresh_token&refresh_token=refresh-1&client_id=client", _bench.Http.BodyOf(0));
            Assert.Equal("refresh-2", _bench.Store.Tokens.RefreshToken);
        }

        [Fact]
        public async Task Keeps_the_old_refresh_token_when_no_new_one_is_sent()
        {
            _bench.Http.Reply(200, "{\"access_token\":\"access-2\",\"expires_in\":3600}");
            await _bench.Auth.GetAccessTokenAsync("access-1", None);
            Assert.Equal("refresh-1", _bench.Store.Tokens.RefreshToken);
        }

        [Fact]
        public async Task Signs_out_when_the_sign_in_has_ended()
        {
            var raised = false;
            _bench.Auth.SignedOut += (_, _) => raised = true;
            _bench.Http.Reply(400, "{\"error\":\"invalid_grant\"}");
            await Assert.ThrowsAsync<SignedOutException>(() => _bench.Auth.GetAccessTokenAsync("access-1", None));
            Assert.True(raised);
            Assert.False(_bench.Auth.IsSignedIn);
        }

        [Fact]
        public async Task Does_not_sign_out_when_the_background_task_was_faster()
        {
            _bench.Http.Reply(_ =>
            {
                _bench.Store.Tokens = new TokenSet
                {
                    ClientId = "client", RefreshToken = "refresh-2", SignedInUtc = _bench.Clock.Now,
                    AccessToken = "access-2", AccessExpiresUtc = _bench.Clock.Now.AddHours(1)
                };
                return FakeHttp.Make(400, "{\"error\":\"invalid_grant\"}");
            });
            Assert.Equal("access-2", await _bench.Auth.GetAccessTokenAsync("access-1", None));
        }

        [Fact]
        public async Task Stays_signed_in_when_the_server_is_down()
        {
            _bench.Http.Reply(503, "<html>");
            await Assert.ThrowsAsync<ApiException>(() => _bench.Auth.GetAccessTokenAsync("access-1", None));
            Assert.True(_bench.Auth.IsSignedIn);
        }
    }

    public class SpotifyClientTests
    {
        private readonly ApiBench _bench = new();
        private static readonly CancellationToken None = CancellationToken.None;

        [Fact]
        public async Task Retries_once_with_a_new_token_after_401()
        {
            _bench.Http.Reply(401, "{\"error\":{\"status\":401}}")
                .Reply(200, "{\"access_token\":\"access-2\",\"expires_in\":3600}")
                .Reply(200, "{\"id\":\"me\",\"display_name\":\"Я\"}");
            Assert.Equal("Я", (await _bench.Client.GetMeAsync(None)).DisplayName);
            Assert.Equal("Bearer access-2", _bench.Http.Requests[2].Headers["Authorization"]);
        }

        [Fact]
        public async Task Waits_a_little_but_not_forever_when_told_to_slow_down()
        {
            _bench.Http.Reply(429, "", ("Retry-After", "2")).Reply(200, "{\"id\":\"me\"}");
            await _bench.Client.GetMeAsync(None);
            Assert.Equal(TimeSpan.FromSeconds(2), _bench.Pauses.Single());

            _bench.Http.Reply(429, "", ("Retry-After", "3600"));
            for (var i = 0; i < 2; i++)
            {
                var error = await Assert.ThrowsAsync<ApiException>(() => _bench.Client.GetMeAsync(None));
                Assert.Equal(ApiError.TooManyRequests, error.Error);
            }
            Assert.Equal(3, _bench.Http.Requests.Count);
            _bench.Clock.Now = _bench.Clock.Now.AddSeconds(3601);
            _bench.Store.Tokens.AccessExpiresUtc = _bench.Clock.Now.AddHours(1);
            _bench.Http.Reply(200, "{\"id\":\"me\"}");
            await _bench.Client.GetMeAsync(None);
        }

        [Fact]
        public async Task Repeats_a_failed_read_but_not_a_command()
        {
            _bench.Http.Reply(502).Reply(200, "{\"id\":\"me\"}");
            await _bench.Client.GetMeAsync(None);
            _bench.Http.Reply(502);
            await Assert.ThrowsAsync<ApiException>(() => _bench.Client.NextAsync(None));
            Assert.Equal(3, _bench.Http.Requests.Count);
        }

        [Theory]
        [InlineData(403, "PREMIUM_REQUIRED", ApiError.PremiumRequired)]
        [InlineData(404, "NO_ACTIVE_DEVICE", ApiError.NoActiveDevice)]
        [InlineData(403, "UNKNOWN", ApiError.NotAllowed)]
        public async Task Explains_player_errors(int status, string reason, ApiError expected)
        {
            _bench.Http.Reply(status, "{\"error\":{\"status\":" + status + ",\"message\":\"m\",\"reason\":\"" + reason + "\"}}");
            Assert.Equal(expected, (await Assert.ThrowsAsync<ApiException>(() => _bench.Client.PauseAsync(None))).Error);
        }

        [Fact]
        public async Task Nothing_playing_is_null()
        {
            _bench.Http.Reply(204);
            Assert.Null(await _bench.Client.GetPlaybackAsync(None));
        }

        [Fact]
        public async Task Skips_missing_entries()
        {
            _bench.Http.Reply(200, "{\"items\":[{\"item\":null},null,{\"item\":{\"id\":\"1\",\"name\":\"n\",\"uri\":\"u\",\"is_local\":true}}],\"total\":3,\"next\":null}");
            var page = await _bench.Client.GetPlaylistTracksAsync("p", 0, None);
            Assert.False(page.Items.Single().CanPlay);
            _bench.Http.Reply(200, "{\"playlists\":{\"items\":[null,{\"id\":\"x\",\"name\":\"y\"}],\"total\":2}}");
            var found = await _bench.Client.SearchAsync("кино & co", "playlist", 0, None);
            Assert.Single(found.Playlists.Items);
            Assert.Empty(found.Tracks.Items);
            Assert.Contains("q=%D0%BA%D0%B8%D0%BD%D0%BE%20%26%20co&", _bench.Http.Requests[1].Uri.AbsoluteUri);
        }

        [Fact]
        public void Picks_a_suitable_picture()
        {
            var images = new[] { (640, "big"), (300, "middle"), (64, "small") }
                .Select(i => new Image { Width = i.Item1, Url = i.Item2 }).ToList();
            Assert.Equal("middle", images.Pick(100));
            Assert.Equal("big", images.Pick(2000));
            Assert.Equal("only", new[] { new Image { Url = "only" } }.Pick(100));
            Assert.Null(((Image[])null).Pick(1));
        }

        /// <summary>Calls every method once and writes the requests down, to compare them with Spotify's published schema.</summary>
        [Fact]
        public async Task Lists_all_requests()
        {
            var c = _bench.Client;
            _bench.Http.Default = r => FakeHttp.Make(200, r.Uri.AbsolutePath.EndsWith("contains") ? "[true]" : "{\"artists\":{\"items\":[]},\"items\":[],\"devices\":[]}");
            await c.GetMeAsync(None);
            await c.GetPlaylistsAsync(50, None);
            await c.GetSavedAlbumsAsync(0, None);
            await c.GetSavedTracksAsync(0, None);
            await c.GetFollowedArtistsAsync("x", None);
            await c.SaveAsync("spotify:track:1", true, None);
            await c.SaveAsync("spotify:track:1", false, None);
            await c.IsSavedAsync("spotify:track:1", None);
            _bench.Http.Reply(200, "{}");
            await c.GetAlbumAsync("1", None);
            await c.GetAlbumTracksAsync("1", 50, None);
            await c.GetArtistAsync("1", None);
            await c.GetArtistAlbumsAsync("1", "album,single", 10, None);
            _bench.Http.Reply(200, "{\"items\":{\"total\":3}}");
            await c.GetPlaylistAsync("1", None);
            await c.GetPlaylistTracksAsync("1", 0, None);
            _bench.Http.Reply(200, "{}");
            await c.SearchAsync("a", "track,artist,album,playlist", 10, None);
            await c.GetPlaybackAsync(None);
            await c.GetDevicesAsync(None);
            await c.GetQueueAsync(None);
            await c.GetRecentAsync(None);
            await c.PlayContextAsync("spotify:album:1", "spotify:track:1", "d", None);
            await c.PlayContextAtAsync("spotify:album:1", 3, null, None);
            await c.PlayTracksAsync(new[] { "spotify:track:1" }, 0, null, None);
            await c.ResumeAsync("d", None);
            await c.PauseAsync(None);
            await c.NextAsync(None);
            await c.PreviousAsync(None);
            await c.SeekAsync(1000, None);
            await c.SetShuffleAsync(true, None);
            await c.SetRepeatAsync("context", None);
            await c.SetVolumeAsync(30, None);
            await c.EnqueueAsync("spotify:track:1", "d", None);
            await c.TransferAsync("d", true, None);

            var target = Environment.GetEnvironmentVariable("KVARTA_REQUEST_LOG");
            if (target != null) File.WriteAllLines(target, _bench.Http.Requests.Select((r, i) => _bench.Http.Line(i) + "\t" + (r.Body == null ? "" : _bench.Http.BodyOf(i))));
            Assert.Equal(32, _bench.Http.Requests.Count);
        }
    }

    public class LibraryTests
    {
        private readonly ApiBench _bench = new();
        private readonly MemoryFiles _files = new();
        private LibraryService Library => new(_bench.Client, _files, _bench.Clock.Get);

        private static string Albums(int from, int count, bool more) =>
            "{\"items\":[" + string.Join(",", Enumerable.Range(from, count).Select(i => "{\"album\":{\"id\":\"" + i + "\",\"name\":\"A" + i + "\"}}")) +
            "],\"next\":" + (more ? "\"x\"" : "null") + "}";

        [Fact]
        public async Task Loads_all_pages_then_opens_from_the_copy()
        {
            _bench.Http.Reply(200, Albums(0, 50, true)).Reply(200, Albums(50, 7, false));
            var shown = 0;
            await Library.LoadAlbumsAsync(l => shown = l.Count, false, default);
            Assert.Equal(57, shown);
            shown = 0;
            await Library.LoadAlbumsAsync(l => shown = l.Count, false, default);
            Assert.Equal(57, shown);
            Assert.Equal(2, _bench.Http.Requests.Count);
        }

        [Fact]
        public async Task Shows_the_copy_without_a_network()
        {
            _bench.Http.Reply(200, Albums(0, 3, false));
            await Library.LoadAlbumsAsync(_ => { }, false, default);
            _bench.Clock.Now = _bench.Clock.Now.AddMinutes(20);
            _bench.Http.Reply(_ => throw new NetworkException("offline", null));
            var shown = 0;
            await Assert.ThrowsAsync<NetworkException>(() => Library.LoadAlbumsAsync(l => shown = l.Count, false, default));
            Assert.Equal(3, shown);
        }

        [Fact]
        public async Task Reloads_after_a_change_and_survives_a_damaged_copy()
        {
            var library = Library;
            _files.Files["albums.json"] = "{ broken";
            _bench.Http.Reply(200, Albums(0, 1, false));
            await library.LoadAlbumsAsync(_ => { }, false, default);
            _bench.Http.Reply(200).Reply(200, Albums(0, 2, false));
            await library.SaveAsync("spotify:album:2", true, default);
            var shown = 0;
            await library.LoadAlbumsAsync(l => shown = l.Count, false, default);
            Assert.Equal(2, shown);
        }

        [Theory]
        [InlineData("The Example", "e")]
        [InlineData("Ёлка", "е")]
        [InlineData("«Берег»", "б")]
        [InlineData("42", "#")]
        [InlineData("東京", "…")]
        [InlineData(null, "…")]
        [InlineData("The", "t")]
        public void Finds_the_letter(string name, string key) => Assert.Equal(key, AlphaGroups.KeyOf(name));

        [Fact]
        public void Adds_the_second_alphabet_only_when_needed()
        {
            Assert.Equal(27, AlphaGroups.Build(new[] { "b", "a" }, s => s).Count);
            var groups = AlphaGroups.Build(new[] { "Лето", "ab", "aa" }, s => s);
            Assert.Equal(27 + 28, groups.Count);
            Assert.Equal(new[] { "aa", "ab" }, groups.Single(g => g.Key == "a"));
        }
    }
}
