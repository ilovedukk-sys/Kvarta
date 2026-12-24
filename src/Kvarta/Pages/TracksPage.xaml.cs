using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Common;
using Kvarta.Controls;
using Kvarta.Core.Api;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    /// <summary>An album or a playlist. The parameter is its Spotify address.</summary>
    public sealed partial class TracksPage : TrackPage
    {
        private string _uri;
        private bool _complete;
        private bool _saved;
        private int _count;
        private CoverItem _item;
        private Artist _artist;

        public TracksPage()
        {
            InitializeComponent();
        }

        private bool IsAlbum
        {
            get { return _uri.StartsWith("spotify:album:", StringComparison.Ordinal); }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            var uri = (string)e.Parameter;
            // The page is cached: on the way back it still holds everything unless another album was open since.
            if (uri == _uri && _complete && e.NavigationMode != NavigationMode.New)
            {
                ShowPin();
                return;
            }
            Reset(uri);
            Run(LoadAsync);
        }

        private void Reset(string uri)
        {
            _uri = uri;
            _complete = false;
            _count = 0;
            _artist = null;
            _item = Previews.Find(uri) ?? new CoverItem { Uri = uri, Title = "" };
            KindText.Text = Texts.Get(IsAlbum ? "KindAlbum" : "KindPlaylist");
            DetailsText.Text = "";
            HiddenText.Visibility = Visibility.Collapsed;
            ArtistButton.Visibility = Visibility.Collapsed;
            SaveButton.IsEnabled = false;
            ShowSaved(false);
            ShowHeader();
            ShowPin();
            Songs.ItemTemplate = (DataTemplate)Application.Current.Resources[
                IsAlbum ? "NumberedSongTemplate" : "SongTemplate"];
            Songs.Show(null);
        }

        private void ShowHeader()
        {
            TitleText.Text = _item.Title ?? "";
            SubtitleText.Text = _item.Subtitle ?? "";
            Artwork.SetUrl(Cover, _item.Image);
        }

        private async Task LoadAsync(CancellationToken token)
        {
            if (IsAlbum) await LoadAlbumAsync(token);
            else await LoadPlaylistAsync(token);
            _complete = true;

            ShowSaved(await Services.Client.IsSavedAsync(_uri, token));
            SaveButton.IsEnabled = true;
        }

        private async Task LoadAlbumAsync(CancellationToken token)
        {
            var id = App.IdOf(_uri);
            var album = await Services.Client.GetAlbumAsync(id, token);
            token.ThrowIfCancellationRequested();

            _item = CoverItem.From(album);
            _count = album.TotalTracks;
            _artist = album.Artists == null ? null : album.Artists.FirstOrDefault(a => a.Id != null);
            ArtistButton.Visibility = _artist == null ? Visibility.Collapsed : Visibility.Visible;
            ShowHeader();
            DetailsText.Text = album.Year + "\n" + Texts.Songs(_count);

            var songs = new PagedList<Track, TrackRow>(SpotifyClient.PageSize,
                (offset, t) => Services.Client.GetAlbumTracksAsync(id, offset, t), TrackRow.InAlbum);
            songs.Failed += OnSongsFailed;
            songs.Seed(album.Tracks);
            Songs.Show(songs);
        }

        private async Task LoadPlaylistAsync(CancellationToken token)
        {
            var id = App.IdOf(_uri);
            var playlist = await Services.Client.GetPlaylistAsync(id, token);
            token.ThrowIfCancellationRequested();

            _item = CoverItem.From(playlist);
            ShowHeader();
            if (playlist.Items == null)
            {
                // Spotify does not list the songs of its own editorial playlists, but does play them.
                HiddenText.Visibility = Visibility.Visible;
                return;
            }
            _count = playlist.Items.Count;
            DetailsText.Text = Texts.Songs(_count);
            var songs = new PagedList<Track, TrackRow>(SpotifyClient.PageSize,
                (offset, t) => Services.Client.GetPlaylistTracksAsync(id, offset, t), TrackRow.InMix);
            songs.Failed += OnSongsFailed;
            Songs.Show(songs);
        }

        private void OnSongsFailed(object sender, LoadFailure failure)
        {
            _complete = false; // The next visit loads everything again.
            ReportFailure(sender, failure);
        }

        private void ShowSaved(bool saved)
        {
            _saved = saved;
            SaveButton.Icon = new SymbolIcon(saved ? Symbol.Remove : Symbol.Add);
            SaveButton.Label = Texts.Get(saved ? "CommandUnsave" : "CommandSave");
        }

        private void ShowPin()
        {
            var pinned = Services.Pins.Contains(_uri);
            PinButton.Icon = new SymbolIcon(pinned ? Symbol.UnPin : Symbol.Pin);
            PinButton.Label = Texts.Get(pinned ? "CommandUnpin" : "CommandPin");
        }

        private void OnPlay(object sender, RoutedEventArgs e)
        {
            Command(() => Services.Player.PlayContextAsync(_uri, null));
        }

        private void OnShuffle(object sender, RoutedEventArgs e)
        {
            Command(() => Services.Player.ShuffleContextAsync(_uri, _count));
        }

        private void OnSong(object sender, TrackAction action)
        {
            Handle(action, track => Services.Player.PlayContextAsync(_uri, track.Uri));
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            var wanted = !_saved;
            Run(async token =>
            {
                await Services.Library.SaveAsync(_uri, wanted, token);
                ShowSaved(wanted);
            });
        }

        private void OnPin(object sender, RoutedEventArgs e)
        {
            Run(async token =>
            {
                await Services.Pins.ToggleAsync(_item);
                ShowPin();
            });
        }

        private void OnPinToStart(object sender, RoutedEventArgs e)
        {
            Run(token => Services.Pins.PinToStartAsync(_item, token));
        }

        private void OnArtist(object sender, RoutedEventArgs e)
        {
            if (_artist != null) Open(CoverItem.From(_artist));
        }
    }
}
