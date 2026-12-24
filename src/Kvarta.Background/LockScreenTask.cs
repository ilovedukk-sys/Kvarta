using System;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Kvarta.Core.Platform;
using Windows.ApplicationModel.Background;
using Windows.Foundation.Collections;
using Windows.Media;
using Windows.Media.Playback;

namespace Kvarta.Background
{
    /// <summary>
    /// Shows player buttons on the lock screen. Windows Phone gives them only to an app that plays sound,
    /// so the task plays silence, follows the music on the other device and passes the buttons to Spotify.
    /// </summary>
    public sealed class LockScreenTask : IBackgroundTask
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(12);
        private static readonly TimeSpan AppSilence = TimeSpan.FromSeconds(25);
        private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan CommandDelay = TimeSpan.FromMilliseconds(700);

        private readonly CancellationTokenSource _end = new CancellationTokenSource();
        private readonly SpotifyAccess _access = new SpotifyAccess();
        private SystemMediaTransportControls _controls;
        private bool _playing;
        private DateTime _lastPlayed = DateTime.UtcNow;
        private DateTime _lastMessage = DateTime.MinValue;

        public async void Run(IBackgroundTaskInstance taskInstance)
        {
            var deferral = taskInstance.GetDeferral();
            taskInstance.Canceled += (s, reason) => _end.Cancel();
            try
            {
                _controls = SystemMediaTransportControls.GetForCurrentView();
                _controls.ButtonPressed += OnButton;
                _controls.IsEnabled = true;
                _controls.IsPlayEnabled = true;
                _controls.IsPauseEnabled = true;
                _controls.IsNextEnabled = true;
                _controls.IsPreviousEnabled = true;
                BackgroundMediaPlayer.MessageReceivedFromForeground += OnMessage;

                var player = BackgroundMediaPlayer.Current;
                player.IsLoopingEnabled = true;
                player.AutoPlay = true;
                player.SetUriSource(new Uri("ms-appx:///Assets/silence.wav"));

                await FollowAsync();
            }
            catch (Exception)
            {
                // The buttons are an extra: without them the app works as before.
            }
            finally
            {
                BackgroundMediaPlayer.MessageReceivedFromForeground -= OnMessage;
                if (_controls != null)
                {
                    _controls.ButtonPressed -= OnButton;
                    _controls.IsEnabled = false;
                }
                BackgroundMediaPlayer.Shutdown();
                _access.Http.Dispose();
                deferral.Complete();
            }
        }

        private async Task FollowAsync()
        {
            while (!_end.IsCancellationRequested)
            {
                // While the app is open it sends every change itself, so there is no need to ask Spotify twice.
                if (DateTime.UtcNow - _lastMessage > AppSilence) await RefreshAsync();
                if (_playing) _lastPlayed = DateTime.UtcNow;
                if (DateTime.UtcNow - _lastPlayed > IdleLimit) return;
                try
                {
                    await Task.Delay(Interval, _end.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        private async Task RefreshAsync()
        {
            try
            {
                var state = await _access.Client.GetPlaybackAsync(_end.Token);
                if (state == null || state.Item == null) _playing = false;
                else Show(state.Item.Name, state.Item.ArtistNames, state.IsPlaying);
            }
            catch (Exception)
            {
                // No network for a moment: keep what is shown.
            }
        }

        private void Show(string title, string artist, bool playing)
        {
            _playing = playing;
            _controls.PlaybackStatus = playing ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
            var display = _controls.DisplayUpdater;
            display.Type = MediaPlaybackType.Music;
            display.MusicProperties.Title = title ?? "";
            display.MusicProperties.Artist = artist ?? "";
            display.Update();
        }

        private void OnMessage(object sender, MediaPlayerDataReceivedEventArgs e)
        {
            var data = e.Data;
            if (data.ContainsKey(RemoteProtocol.StopKey))
            {
                _end.Cancel();
                return;
            }
            if (!data.ContainsKey(RemoteProtocol.TitleKey)) return;
            _lastMessage = DateTime.UtcNow;
            Show((string)data[RemoteProtocol.TitleKey], (string)data[RemoteProtocol.ArtistKey],
                (bool)data[RemoteProtocol.PlayingKey]);
        }

        private async void OnButton(SystemMediaTransportControls sender,
            SystemMediaTransportControlsButtonPressedEventArgs args)
        {
            try
            {
                await SendAsync(_access.Client, args.Button);
                await Task.Delay(CommandDelay);
                await RefreshAsync();
                BackgroundMediaPlayer.SendMessageToForeground(new ValueSet { { RemoteProtocol.RefreshKey, true } });
            }
            catch (Exception)
            {
                await RefreshAsync();
            }
        }

        private Task SendAsync(SpotifyClient client, SystemMediaTransportControlsButton button)
        {
            var token = _end.Token;
            switch (button)
            {
                case SystemMediaTransportControlsButton.Play:
                    _controls.PlaybackStatus = MediaPlaybackStatus.Playing;
                    return client.ResumeAsync(null, token);
                case SystemMediaTransportControlsButton.Pause:
                    _controls.PlaybackStatus = MediaPlaybackStatus.Paused;
                    return client.PauseAsync(token);
                case SystemMediaTransportControlsButton.Next:
                    return client.NextAsync(token);
                case SystemMediaTransportControlsButton.Previous:
                    return client.PreviousAsync(token);
                default:
                    return Task.FromResult(0);
            }
        }
    }
}
