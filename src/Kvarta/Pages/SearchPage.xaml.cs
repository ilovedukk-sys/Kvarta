using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Common;
using Kvarta.Controls;
using Kvarta.Core.Api;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    public sealed partial class SearchPage : TrackPage
    {
        private const string AllTypes = "track,artist,album,playlist";

        private readonly DispatcherTimer _typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        private PagedList<Track, TrackRow> _songs;
        private string _shown;

        public SearchPage()
        {
            InitializeComponent();
            _typing.Tick += (s, e) => Search();
            Loaded += (s, e) =>
            {
                if (_shown == null) Query.Focus(FocusState.Programmatic);
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.NavigationMode != NavigationMode.New) return;
            _shown = null;
            Query.Text = "";
            Results.Visibility = Visibility.Collapsed;
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _typing.Stop();
            base.OnNavigatedFrom(e);
        }

        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            _typing.Stop();
            _typing.Start();
        }

        private void OnKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            Search();
            Results.Focus(FocusState.Programmatic); // Hides the keyboard.
        }

        private void Search()
        {
            _typing.Stop();
            var text = Query.Text.Trim();
            if (text.Length < 2 || text == _shown) return;
            Run(async token =>
            {
                var found = await Services.Client.SearchAsync(text, AllTypes, 0, token);
                // The user may have typed on while the answer was on its way.
                if (text == Query.Text.Trim()) Show(text, found);
            });
        }

        private void Show(string text, SearchResults found)
        {
            _shown = text;
            Results.Visibility = Visibility.Visible;

            _songs = CreateList(text, "track", r => r.Tracks, TrackRow.InMix, found.Tracks);
            Songs.Show(_songs);
            ShowIfEmpty(NoSongs, _songs.Count);

            var artists = CreateList(text, "artist", r => r.Artists, CoverItem.From, found.Artists);
            Artists.ItemsSource = artists;
            ShowIfEmpty(NoArtists, artists.Count);

            var albums = CreateList(text, "album", r => r.Albums, CoverItem.From, found.Albums);
            Albums.ItemsSource = albums;
            ShowIfEmpty(NoAlbums, albums.Count);

            var playlists = CreateList(text, "playlist", r => r.Playlists, CoverItem.From, found.Playlists);
            Playlists.ItemsSource = playlists;
            ShowIfEmpty(NoPlaylists, playlists.Count);
        }

        private static PagedList<TItem, TView> CreateList<TItem, TView>(string text, string type,
            Func<SearchResults, Page<TItem>> select, Func<TItem, TView> view, Page<TItem> first)
        {
            Func<int, CancellationToken, Task<Page<TItem>>> load = async (offset, token) =>
                select(await Services.Client.SearchAsync(text, type, offset, token));
            var list = new PagedList<TItem, TView>(SpotifyClient.SearchPageSize, load, view);
            list.Failed += ReportFailure;
            list.Seed(first);
            return list;
        }

        private static void ShowIfEmpty(TextBlock label, int count)
        {
            label.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnSong(object sender, TrackAction action)
        {
            Handle(action, track => Services.Player.PlayTracksAsync(_songs.Select(r => r.Track).ToList(), track));
        }

        private void OnCover(object sender, ItemClickEventArgs e)
        {
            Open((CoverItem)e.ClickedItem);
        }
    }
}
