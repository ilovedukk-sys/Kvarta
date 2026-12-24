using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kvarta.Common;
using Kvarta.Controls;
using Kvarta.Core.Api;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    public sealed partial class QueuePage : TrackPage
    {
        private List<Track> _tracks = new List<Track>();
        private string _shownUri;

        public QueuePage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            Services.Player.Changed += OnPlayerChanged;
            Load();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            Services.Player.Changed -= OnPlayerChanged;
            base.OnNavigatedFrom(e);
        }

        private void OnPlayerChanged(object sender, EventArgs e)
        {
            var track = Services.Player.Track;
            if (track != null && track.Uri != _shownUri) Load();
        }

        private void Load()
        {
            _shownUri = Services.Player.Track == null ? null : Services.Player.Track.Uri;
            Run(async token =>
            {
                var queue = await Services.Client.GetQueueAsync(token);
                token.ThrowIfCancellationRequested();
                _tracks = new List<Track>();
                if (queue != null)
                {
                    _tracks.Add(queue.Current);
                    if (queue.Next != null) _tracks.AddRange(queue.Next);
                    _tracks.RemoveAll(t => t == null);
                }
                Songs.Show(_tracks.Select(TrackRow.InMix).ToList());
                Empty.Visibility = _tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            });
        }

        private void OnSong(object sender, TrackAction action)
        {
            Handle(action, PlayFromQueueAsync);
        }

        /// <summary>Spotify cannot jump inside the queue, so the song starts from the album or playlist it came from.</summary>
        private async Task PlayFromQueueAsync(Track track)
        {
            var state = Services.Player.State;
            var context = state == null ? null : state.Context;
            if (context != null && App.PageFor(context.Uri) == typeof(TracksPage))
            {
                try
                {
                    await Services.Player.PlayContextAsync(context.Uri, track.Uri);
                    return;
                }
                catch (ApiException error) when (error.Status == 400 || error.Error == ApiError.NotFound)
                {
                    // The song was added by hand and is not in that album or playlist.
                }
            }
            await Services.Player.PlayTracksAsync(_tracks, track);
        }
    }
}
