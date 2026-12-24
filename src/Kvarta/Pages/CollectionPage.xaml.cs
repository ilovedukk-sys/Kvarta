using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Common;
using Kvarta.Controls;
using Kvarta.Core.Api;
using Kvarta.Core.Library;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    public sealed partial class CollectionPage : TrackPage
    {
        private PagedList<Track, TrackRow> _songs;
        private int _requested = -1;

        public CollectionPage()
        {
            InitializeComponent();
            // A pivot does not reliably accept a choice before it is on the screen.
            Sections.Loaded += (s, e) => ShowRequested();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.NavigationMode == NavigationMode.New)
            {
                _requested = Sections.Items.Cast<PivotItem>().ToList().FindIndex(i => Equals(i.Tag, e.Parameter));
            }
            LoadCurrent(false);
        }

        private void ShowRequested()
        {
            if (_requested < 0) return;
            Sections.SelectedIndex = _requested;
            _requested = -1;
        }

        public override bool HandleBack()
        {
            foreach (var zoom in new[] { AlbumZoom, ArtistZoom })
            {
                if (zoom.IsZoomedInViewActive) continue;
                zoom.IsZoomedInViewActive = true;
                return true;
            }
            return false;
        }

        private void OnSectionChanged(object sender, SelectionChangedEventArgs e)
        {
            LoadCurrent(false);
        }

        private void OnRefresh(object sender, RoutedEventArgs e)
        {
            LoadCurrent(true);
        }

        private void LoadCurrent(bool force)
        {
            var section = Sections.SelectedItem as PivotItem;
            if (section == null) return;
            switch ((string)section.Tag)
            {
                case "playlists":
                    Run(token => Services.Library.LoadPlaylistsAsync(ShowPlaylists, force, token));
                    break;
                case "albums":
                    Run(token => Services.Library.LoadAlbumsAsync(
                        l => ShowGroups(l.Select(CoverItem.From), AlbumList, AlbumLetters, NoAlbums), force, token));
                    break;
                case "artists":
                    Run(token => Services.Library.LoadArtistsAsync(
                        l => ShowGroups(l.Select(CoverItem.From), ArtistList, ArtistLetters, NoArtists), force, token));
                    break;
                case "songs":
                    if (force || _songs == null) ShowSongs();
                    break;
            }
        }

        private void ShowPlaylists(IList<Playlist> playlists)
        {
            Playlists.ItemsSource = playlists.Select(CoverItem.From).ToList();
            ShowIfEmpty(NoPlaylists, playlists.Count);
        }

        private static void ShowGroups(IEnumerable<CoverItem> items, ListView list, GridView letters, TextBlock empty)
        {
            var groups = AlphaGroups.Build(items, i => i.Title);
            var source = new CollectionViewSource { IsSourceGrouped = true, Source = groups };
            list.ItemsSource = source.View;
            letters.ItemsSource = source.View.CollectionGroups;
            ShowIfEmpty(empty, groups.Sum(g => g.Count));
        }

        private void ShowSongs()
        {
            _songs = new PagedList<Track, TrackRow>(SpotifyClient.PageSize, Services.Client.GetSavedTracksAsync,
                TrackRow.InMix);
            _songs.Failed += ReportFailure;
            _songs.FirstPageLoaded += (s, e) => ShowIfEmpty(NoSongs, _songs.Count);
            Songs.Show(_songs);
        }

        private static void ShowIfEmpty(TextBlock text, int count)
        {
            text.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnCover(object sender, ItemClickEventArgs e)
        {
            Open((CoverItem)e.ClickedItem);
        }

        private void OnSong(object sender, TrackAction action)
        {
            Handle(action, track => Services.Player.PlayTracksAsync(_songs.Select(r => r.Track).ToList(), track));
        }

        private void OnSearch(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(SearchPage));
        }
    }
}
