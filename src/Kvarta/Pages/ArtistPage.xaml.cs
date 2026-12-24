using System.Threading;
using System.Threading.Tasks;
using Kvarta.Common;
using Kvarta.Core.Api;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    /// <summary>An artist's releases. The parameter is the artist's Spotify address.</summary>
    public sealed partial class ArtistPage : PageBase
    {
        private string _uri;
        private bool _complete;
        private bool _followed;
        private CoverItem _item;

        public ArtistPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            var uri = (string)e.Parameter;
            if (uri == _uri && _complete && e.NavigationMode != NavigationMode.New)
            {
                ShowPin();
                return;
            }
            _uri = uri;
            _complete = false;
            _item = Previews.Find(uri) ?? new CoverItem { Uri = uri, Title = "" };
            FollowButton.IsEnabled = false;
            ShowFollowed(false);
            ShowHeader();
            ShowPin();
            ShowReleases(Albums, NoAlbums, "album,compilation");
            ShowReleases(Singles, NoSingles, "single");
            Run(LoadAsync);
        }

        private async Task LoadAsync(CancellationToken token)
        {
            var artist = await Services.Client.GetArtistAsync(App.IdOf(_uri), token);
            token.ThrowIfCancellationRequested();
            _item = CoverItem.From(artist);
            ShowHeader();
            _complete = true;
            ShowFollowed(await Services.Client.IsSavedAsync(_uri, token));
            FollowButton.IsEnabled = true;
        }

        private void ShowHeader()
        {
            NameText.Text = _item.Title ?? "";
            Artwork.SetUrl(Portrait, _item.Image);
        }

        private void ShowReleases(ListView list, TextBlock empty, string groups)
        {
            empty.Visibility = Visibility.Collapsed;
            var id = App.IdOf(_uri);
            var releases = new PagedList<Album, CoverItem>(SpotifyClient.ArtistAlbumsPageSize,
                (offset, token) => Services.Client.GetArtistAlbumsAsync(id, groups, offset, token), CoverItem.WithYear);
            releases.Failed += (s, failure) =>
            {
                _complete = false; // The next visit loads everything again.
                ReportFailure(s, failure);
            };
            releases.FirstPageLoaded += (s, e) =>
                empty.Visibility = releases.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            list.ItemsSource = releases;
        }

        private void ShowFollowed(bool followed)
        {
            _followed = followed;
            FollowButton.Icon = new SymbolIcon(followed ? Symbol.Remove : Symbol.Add);
            FollowButton.Label = Texts.Get(followed ? "CommandUnfollow" : "CommandFollow");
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

        private void OnFollow(object sender, RoutedEventArgs e)
        {
            var wanted = !_followed;
            Run(async token =>
            {
                await Services.Library.SaveAsync(_uri, wanted, token);
                ShowFollowed(wanted);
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

        private void OnCover(object sender, ItemClickEventArgs e)
        {
            Open((CoverItem)e.ClickedItem);
        }
    }
}
