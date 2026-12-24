using System;
using Kvarta.Core.Platform;
using Kvarta.Core.Playback;
using Windows.Foundation.Collections;
using Windows.Media.Playback;
using Windows.UI.Core;
using Windows.UI.Xaml;

namespace Kvarta.Common
{
    /// <summary>
    /// The optional buttons on the lock screen. The system shows them only for an app that plays sound itself,
    /// so a background task plays silence and passes the buttons on to Spotify.
    /// </summary>
    public static class LockScreenRemote
    {
        private static bool _running;

        /// <summary>Starts the task with the first playing song and keeps it informed afterwards.</summary>
        public static void Update(PlayerService player)
        {
            if (!Settings.LockScreenButtons || player.Track == null) return;
            if (!_running && !player.IsPlaying) return;
            if (!_running)
            {
                // Touching the player starts the background task.
                BackgroundMediaPlayer.MessageReceivedFromBackground += OnMessage;
                _running = true;
            }
            Send(new ValueSet
            {
                { RemoteProtocol.TitleKey, player.Track.Name ?? "" },
                { RemoteProtocol.ArtistKey, player.Track.ArtistNames },
                { RemoteProtocol.PlayingKey, player.IsPlaying }
            });
        }

        public static void Stop()
        {
            if (!_running) return;
            _running = false;
            BackgroundMediaPlayer.MessageReceivedFromBackground -= OnMessage;
            Send(new ValueSet { { RemoteProtocol.StopKey, true } });
        }

        private static void Send(ValueSet message)
        {
            try
            {
                BackgroundMediaPlayer.SendMessageToBackground(message);
            }
            catch (Exception)
            {
                // The system has already ended the task. It will start again with the next song.
                _running = false;
                BackgroundMediaPlayer.MessageReceivedFromBackground -= OnMessage;
            }
        }

        private static async void OnMessage(object sender, MediaPlayerDataReceivedEventArgs e)
        {
            if (!e.Data.ContainsKey(RemoteProtocol.RefreshKey)) return;
            await ((App)Application.Current).Dispatcher.RunAsync(CoreDispatcherPriority.Normal, async () =>
            {
                try
                {
                    await Services.Player.RefreshAsync(default(System.Threading.CancellationToken));
                }
                catch (Exception)
                {
                    // The regular refresh will try again.
                }
            });
        }
    }
}
