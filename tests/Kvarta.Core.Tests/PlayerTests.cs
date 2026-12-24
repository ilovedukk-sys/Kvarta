using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Kvarta.Core.Pairing;
using Kvarta.Core.Playback;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Kvarta.Core.Tests
{
    public class PlayerTests
    {
        private const string Playing =
            "{\"device\":{\"id\":\"d1\",\"name\":\"PC\",\"volume_percent\":40},\"repeat_state\":\"off\",\"shuffle_state\":false," +
            "\"progress_ms\":10000,\"is_playing\":true,\"item\":{\"id\":\"1\",\"name\":\"t\",\"uri\":\"u\",\"duration_ms\":60000}}";
        private const string NoDevice = "{\"error\":{\"status\":404,\"reason\":\"NO_ACTIVE_DEVICE\"}}";

        private readonly ApiBench _bench = new();
        private readonly PlayerService _player;

        public PlayerTests() => _player = new PlayerService(_bench.Client, _bench.Clock.Get);

        private async Task StartPlaying()
        {
            _bench.Http.Reply(200, Playing);
            await _player.RefreshAsync(default);
        }

        [Fact]
        public async Task Moves_the_position_between_refreshes_but_not_past_the_end()
        {
            await StartPlaying();
            _bench.Clock.Now = _bench.Clock.Now.AddSeconds(5);
            Assert.Equal(15000, _player.Position);
            _bench.Clock.Now = _bench.Clock.Now.AddMinutes(5);
            Assert.Equal(60000, _player.Position);
        }

        [Fact]
        public async Task Pause_shows_at_once_and_freezes_the_position()
        {
            await StartPlaying();
            _bench.Clock.Now = _bench.Clock.Now.AddSeconds(5);
            _bench.Http.Reply(204);
            var pause = _player.ToggleAsync();
            Assert.False(_player.IsPlaying);
            _bench.Clock.Now = _bench.Clock.Now.AddSeconds(5);
            Assert.Equal(15000, _player.Position);
            await pause;
            Assert.Equal("PUT /me/player/pause", _bench.Http.Line(1));
        }

        [Fact]
        public async Task Late_answer_does_not_undo_a_command()
        {
            await StartPlaying();
            Task pause = null;
            _bench.Http.Reply(_ =>
            {
                _bench.Http.Reply(204);
                pause = _player.ToggleAsync();
                return FakeHttp.Make(200, Playing);
            });
            await _player.RefreshAsync(default);
            Assert.False(_player.IsPlaying);
            await pause;
        }

        [Fact]
        public async Task Wakes_the_last_device_when_none_is_active()
        {
            await StartPlaying();
            _bench.Http.Reply(404, NoDevice)
                .Reply(200, "{\"devices\":[{\"id\":\"d0\"},{\"id\":\"d1\"}]}")
                .Reply(204);
            await _player.PlayContextAsync("spotify:album:1", null);
            Assert.Equal("PUT /me/player/play?device_id=d1", _bench.Http.Line(3));
        }

        [Fact]
        public async Task Asks_the_user_when_it_is_unclear_which_device_to_use()
        {
            _bench.Http.Reply(404, NoDevice).Reply(200, "{\"devices\":[{\"id\":\"a\"},{\"id\":\"b\"}]}");
            var error = await Assert.ThrowsAsync<ApiException>(() => _player.ToggleAsync());
            Assert.Equal(ApiError.NoActiveDevice, error.Error);
        }

        [Fact]
        public async Task Back_restarts_the_track_first()
        {
            await StartPlaying();
            _bench.Http.Reply(204);
            await _player.PreviousAsync();
            Assert.Equal("PUT /me/player/seek?position_ms=0", _bench.Http.Line(1));
            _bench.Http.Reply(204);
            await _player.PreviousAsync();
            Assert.Equal("POST /me/player/previous", _bench.Http.Line(2));
        }

        [Fact]
        public async Task Sends_a_window_of_a_long_list_around_the_chosen_track()
        {
            var tracks = Enumerable.Range(0, 400).Select(i => new Track { Uri = "t" + i, IsLocal = i == 5 }).ToList();
            _bench.Http.Reply(204);
            await _player.PlayTracksAsync(tracks, tracks[250]);
            var body = JObject.Parse(_bench.Http.BodyOf(0));
            Assert.Equal(100, body["uris"].Count());
            Assert.Equal("t250", (string)body["uris"][(int)body["offset"]["position"]]);
        }

        [Fact]
        public async Task Refreshes_soon_after_the_track_ends()
        {
            Assert.Equal(TimeSpan.FromSeconds(15), _player.NextDelay(null));
            await StartPlaying();
            Assert.Equal(TimeSpan.FromSeconds(5), _player.NextDelay(null));
            _bench.Clock.Now = _bench.Clock.Now.AddSeconds(48);
            Assert.Equal(2.9, _player.NextDelay(null).TotalSeconds, 3);
        }

        [Fact]
        public async Task Watching_reports_a_problem_once_and_stops_on_request()
        {
            var problems = new List<bool>();
            _player.ProblemChanged += (_, p) => problems.Add(p.IsOffline);
            _bench.Http.Default = _ => throw new Kvarta.Core.Net.NetworkException("x", null);
            _player.Start();
            await Task.Delay(100);
            _player.Stop();
            Assert.Equal(new[] { true }, problems);
        }

        [Theory]
        [InlineData(0, "0:00")]
        [InlineData(187999, "3:07")]
        [InlineData(3729000, "1:02:09")]
        [InlineData(-5, "0:00")]
        public void Writes_time(int ms, string text) => Assert.Equal(text, TimeText.Of(ms));
    }

    public class PairingTests
    {
        private static readonly string Valid = "kvarta1|0123456789abcdef0123456789abcdef|" + new string('A', 131) + "|1798113600";

        private static string Seal(string text, string code)
        {
            var salt = RandomNumberGenerator.GetBytes(16);
            var iv = RandomNumberGenerator.GetBytes(12);
            var key = Rfc2898DeriveBytes.Pbkdf2(code, salt, PairingBox.Iterations, HashAlgorithmName.SHA256, 32);
            var plain = Encoding.UTF8.GetBytes(text);
            var data = new byte[plain.Length];
            var tag = new byte[16];
            using (var aes = new AesGcm(key, 16)) aes.Encrypt(iv, plain, data, tag);
            return new JObject
            {
                ["salt"] = Convert.ToBase64String(salt), ["iv"] = Convert.ToBase64String(iv),
                ["data"] = Convert.ToBase64String(data.Concat(tag).ToArray())
            }.ToString(Newtonsoft.Json.Formatting.None);
        }

        private static async Task<(PairingData, string)> Exchange(PairingExchange exchange, string message)
        {
            var output = new MemoryStream();
            var result = await exchange.HandleAsync(new MemoryStream(Encoding.UTF8.GetBytes(message)), output);
            return (result, Encoding.UTF8.GetString(output.ToArray()));
        }

        [Fact]
        public void Reads_the_code()
        {
            var data = PairingData.Parse(Valid);
            Assert.Equal(131, data.RefreshToken.Length);
            Assert.Equal(new DateTime(2026, 12, 24, 12, 0, 0), data.SignedInUtc);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("https://example.com")]
        [InlineData("kvarta1|short|token|1")]
        [InlineData("kvarta1|0123456789abcdef0123456789abcdef|AAAAAAAAAAAAAAAAAAAAAAAA\r\nX: 1|1")]
        public void Ignores_other_codes(string text) => Assert.Null(PairingData.Parse(text));

        [Fact]
        public async Task Accepts_the_right_code_only()
        {
            var code = PairingBox.NewCode(new SystemEntropy());
            Assert.Equal(10, code.Length);
            var exchange = new PairingExchange(code);
            var (wrong, wrongText) = await Exchange(exchange, Seal(Valid, "WRONGCODE2") + "\n");
            Assert.Null(wrong);
            Assert.Equal("wrong\n", wrongText);
            var (right, rightText) = await Exchange(exchange, Seal(Valid, code) + "\n");
            Assert.NotNull(right);
            Assert.Equal("ok\n", rightText);
        }

        [Fact]
        public async Task Locks_after_several_wrong_codes_and_survives_garbage()
        {
            var exchange = new PairingExchange("ABCDEFGHJK");
            for (var i = 0; i < 5; i++) await Exchange(exchange, "{}\n");
            Assert.True(exchange.IsLocked);
            Assert.Null((await Exchange(exchange, Seal(Valid, "ABCDEFGHJK") + "\n")).Item1);
            Assert.Null((await Exchange(new PairingExchange("A"), new string('x', 20000))).Item1);
        }
    }
}
