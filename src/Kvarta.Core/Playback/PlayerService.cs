using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Kvarta.Core.Net;

namespace Kvarta.Core.Playback
{
    /// <summary>
    /// Follows what plays on the user's devices and sends commands.
    /// Create and use it on the UI thread: all events are raised there.
    /// </summary>
    public sealed class PlayerService
    {
        private static readonly TimeSpan PlayingInterval = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan AfterTrackEnd = TimeSpan.FromMilliseconds(900);
        private static readonly TimeSpan AfterCommand = TimeSpan.FromMilliseconds(600);

        private readonly SpotifyClient _client;
        private readonly Func<DateTime> _utcNow;
        private DateTime _receivedUtc;
        private CancellationTokenSource _loop;
        private CancellationTokenSource _sleep;
        private int _commands;

        public PlayerService(SpotifyClient client, Func<DateTime> utcNow = null)
        {
            _client = client;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        /// <summary>Track, device, modes or play/pause changed.</summary>
        public event EventHandler Changed;

        /// <summary>The background refresh failed or recovered. The argument is null after recovery.</summary>
        public event EventHandler<PlayerProblem> ProblemChanged;

        public PlaybackState State { get; private set; }

        /// <summary>The device to use when nothing is playing anywhere.</summary>
        public string PreferredDeviceId { get; set; }

        public Track Track
        {
            get { return State == null ? null : State.Item; }
        }

        public bool IsPlaying
        {
            get { return State != null && State.IsPlaying; }
        }

        /// <summary>Position in milliseconds, extrapolated between refreshes.</summary>
        public int Position
        {
            get
            {
                if (State == null) return 0;
                var position = (double)(State.ProgressMs ?? 0);
                if (State.IsPlaying) position += (_utcNow() - _receivedUtc).TotalMilliseconds;
                var limit = State.Item == null ? 0 : State.Item.DurationMs;
                return (int)Math.Max(0, Math.Min(position, limit));
            }
        }

        // Watching -----------------------------------------------------------

        public void Start()
        {
            if (_loop != null) return;
            _loop = new CancellationTokenSource();
            var ignored = WatchAsync(_loop.Token);
        }

        public void Stop()
        {
            if (_loop == null) return;
            _loop.Cancel();
            _loop = null;
            WakeUp();
        }

        private async Task WatchAsync(CancellationToken token)
        {
            Exception previous = null;
            while (!token.IsCancellationRequested)
            {
                Exception problem = null;
                try
                {
                    await RefreshAsync(token);
                }
                catch (OperationCanceledException)
                {
                    if (token.IsCancellationRequested) return;
                }
                catch (Exception error)
                {
                    problem = error;
                }
                if (token.IsCancellationRequested) return;
                if ((problem == null) != (previous == null))
                {
                    var handler = ProblemChanged;
                    if (handler != null) handler(this, new PlayerProblem(problem));
                }
                previous = problem;
                await SleepAsync(NextDelay(problem));
            }
        }

        internal TimeSpan NextDelay(Exception problem)
        {
            var api = problem as ApiException;
            if (api != null && api.RetryAfter > IdleInterval) return api.RetryAfter;
            if (problem != null || !IsPlaying || State.Item == null) return IdleInterval;
            var left = TimeSpan.FromMilliseconds(State.Item.DurationMs - Position) + AfterTrackEnd;
            return left < PlayingInterval ? left : PlayingInterval;
        }

        private async Task SleepAsync(TimeSpan delay)
        {
            var sleep = new CancellationTokenSource();
            _sleep = sleep;
            try
            {
                await Task.Delay(delay, sleep.Token);
            }
            catch (OperationCanceledException)
            {
                // Woken up by a command.
            }
        }

        private void WakeUp()
        {
            if (_sleep != null) _sleep.Cancel();
        }

        public async Task RefreshAsync(CancellationToken token)
        {
            var before = _commands;
            var state = await _client.GetPlaybackAsync(token);
            // An answer requested before a command would undo what the user has just done.
            if (before == _commands) Apply(state);
        }

        private void Apply(PlaybackState state)
        {
            State = state;
            _receivedUtc = _utcNow();
            if (state != null && state.Device != null && state.Device.Id != null)
            {
                PreferredDeviceId = state.Device.Id;
            }
            RaiseChanged();
        }

        private void RaiseChanged()
        {
            var handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        // Commands -----------------------------------------------------------

        public Task PlayContextAsync(string contextUri, string startUri)
        {
            return RunAsync(null, (device, t) => _client.PlayContextAsync(contextUri, startUri, device, t));
        }

        /// <summary>Plays an album or a playlist in random order, beginning with a random track.</summary>
        public async Task ShuffleContextAsync(string contextUri, int trackCount)
        {
            var start = new Random().Next(Math.Max(1, trackCount));
            await RunAsync(null, (device, t) => _client.PlayContextAtAsync(contextUri, start, device, t));
            await RunAsync(s => s.Shuffle = true, (device, t) => _client.SetShuffleAsync(true, t));
        }

        public Task PlayTracksAsync(IList<Track> tracks, Track start)
        {
            // Spotify accepts a limited list, so keep the part around the chosen track.
            const int limit = 100;
            var playable = tracks.Where(t => t.CanPlay).ToList();
            var index = Math.Max(0, playable.IndexOf(start));
            var skip = Math.Max(0, Math.Min(index - 10, playable.Count - limit));
            var uris = playable.Skip(skip).Take(limit).Select(t => t.Uri).ToList();
            if (uris.Count == 0) return Task.FromResult(0);
            return RunAsync(null, (device, t) => _client.PlayTracksAsync(uris, index - skip, device, t));
        }

        public Task ToggleAsync()
        {
            if (IsPlaying)
            {
                return RunAsync(s => s.IsPlaying = false, (device, t) => _client.PauseAsync(t));
            }
            return RunAsync(s => s.IsPlaying = true, (device, t) => _client.ResumeAsync(device, t));
        }

        public Task NextAsync()
        {
            return RunAsync(null, (device, t) => _client.NextAsync(t));
        }

        /// <summary>Like any player: the first press returns to the beginning of the track.</summary>
        public Task PreviousAsync()
        {
            return Position > 4000
                ? SeekAsync(0)
                : RunAsync(null, (device, t) => _client.PreviousAsync(t));
        }

        public Task SeekAsync(int positionMs)
        {
            return RunAsync(s => s.ProgressMs = positionMs, (device, t) => _client.SeekAsync(positionMs, t));
        }

        public Task ToggleShuffleAsync()
        {
            var on = State == null || !State.Shuffle;
            return RunAsync(s => s.Shuffle = on, (device, t) => _client.SetShuffleAsync(on, t));
        }

        public Task CycleRepeatAsync()
        {
            var current = State == null ? null : State.Repeat;
            var next = current == "context" ? "track" : current == "track" ? "off" : "context";
            return RunAsync(s => s.Repeat = next, (device, t) => _client.SetRepeatAsync(next, t));
        }

        public Task SetVolumeAsync(int percent)
        {
            return RunAsync(s => { if (s.Device != null) s.Device.VolumePercent = percent; },
                (device, t) => _client.SetVolumeAsync(percent, t));
        }

        public Task EnqueueAsync(Track track)
        {
            return RunAsync(null, (device, t) => _client.EnqueueAsync(track.Uri, device, t));
        }

        public Task TransferAsync(Device device)
        {
            PreferredDeviceId = device.Id;
            return RunAsync(s => s.Device = device, (ignored, t) => _client.TransferAsync(device.Id, true, t));
        }

        /// <summary>
        /// Shows the expected result at once, sends the command and then asks Spotify for the real state.
        /// With no active device the command is repeated on the last known one.
        /// </summary>
        private async Task RunAsync(Action<PlaybackState> expect, Func<string, CancellationToken, Task> send)
        {
            _commands++;
            if (State != null && expect != null)
            {
                State.ProgressMs = Position;
                _receivedUtc = _utcNow();
                expect(State);
                RaiseChanged();
            }

            try
            {
                try
                {
                    await send(null, CancellationToken.None);
                }
                catch (ApiException error)
                {
                    if (error.Error != ApiError.NoActiveDevice) throw;
                    var device = await FindDeviceAsync();
                    if (device == null) throw;
                    await send(device, CancellationToken.None);
                }
                await Task.Delay(AfterCommand);
            }
            finally
            {
                _commands++;
                WakeUp();
            }
        }

        private async Task<string> FindDeviceAsync()
        {
            var devices = (await _client.GetDevicesAsync(CancellationToken.None))
                .Where(d => d.Id != null && !d.IsRestricted).ToList();
            var known = devices.FirstOrDefault(d => d.IsActive) ??
                        devices.FirstOrDefault(d => d.Id == PreferredDeviceId);
            if (known != null) return known.Id;
            return devices.Count == 1 ? devices[0].Id : null;
        }
    }

    public sealed class PlayerProblem
    {
        public PlayerProblem(Exception error)
        {
            Error = error;
        }

        public Exception Error { get; private set; }

        public bool IsOffline
        {
            get { return Error is NetworkException; }
        }
    }
}
