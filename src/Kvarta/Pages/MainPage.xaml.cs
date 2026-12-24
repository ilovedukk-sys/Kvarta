using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Common;
using Kvarta.Core.Api;
using Kvarta.Core.Auth;
using Kvarta.Core.Playback;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    /// <summary>The panorama: collection, what plays now, recent albums, pinned things.</summary>
    public sealed partial class MainPage : PageBase
    {
        private readonly HomeModel _model = new HomeModel();

        public MainPage()
        {
            InitializeComponent();
            DataContext = _model;
            Services.Pins.Items.CollectionChanged += (s, e) => _model.HasPinned = Services.Pins.Items.Count > 0;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            Services.Player.Changed += OnPlayerChanged;
            Services.Player.ProblemChanged += OnProblem;
            // The page outlives the user: after a new sign-in it must not show someone else's albums.
            if (e.NavigationMode == NavigationMode.New) _model.Recent.Clear();
            _model.ShowPlayer(Services.Player);
            Run(token => LoadAsync(false, token));
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            Services.Player.Changed -= OnPlayerChanged;
            Services.Player.ProblemChanged -= OnProblem;
            base.OnNavigatedFrom(e);
        }

        private async Task LoadAsync(bool force, CancellationToken token)
        {
            await Services.Pins.LoadAsync();
            await Services.Library.LoadRecentAsync(_model.ShowRecent, force, token);
        }

        private void OnPlayerChanged(object sender, EventArgs e)
        {
            _model.ShowPlayer(Services.Player);
        }

        private static void OnProblem(object sender, PlayerProblem problem)
        {
            if (problem.Error != null && !(problem.Error is SignedOutException)) Notice.Show(Texts.Explain(problem.Error));
        }

        private void OnCollection(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(CollectionPage), ((FrameworkElement)sender).Tag);
        }

        private void OnNowPlaying(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(PlayerPage));
        }

        private void OnSearch(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(SearchPage));
        }

        private void OnDevices(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(DevicesPage));
        }

        private void OnSettings(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(SettingsPage));
        }

        private void OnRefresh(object sender, RoutedEventArgs e)
        {
            Run(async token =>
            {
                await LoadAsync(true, token);
                await Services.Player.RefreshAsync(token);
            });
        }

        private void OnCover(object sender, ItemClickEventArgs e)
        {
            Open((CoverItem)e.ClickedItem);
        }
    }

    public sealed class HomeModel : Observable
    {
        private const int RecentLimit = 20;

        private bool _hasTrack;
        private bool _hasPinned;
        private string _nowTitle;
        private string _nowArtist;
        private string _nowDevice;
        private string _nowImage;

        public HomeModel()
        {
            Recent = new ObservableCollection<CoverItem>();
            HasPinned = Pinned.Count > 0;
        }

        public ObservableCollection<CoverItem> Recent { get; private set; }

        public ObservableCollection<CoverItem> Pinned
        {
            get { return Services.Pins.Items; }
        }

        public bool HasTrack
        {
            get { return _hasTrack; }
            private set { Set(ref _hasTrack, value); }
        }

        public bool HasPinned
        {
            get { return _hasPinned; }
            set { Set(ref _hasPinned, value); }
        }

        public string NowTitle
        {
            get { return _nowTitle; }
            private set { Set(ref _nowTitle, value); }
        }

        public string NowArtist
        {
            get { return _nowArtist; }
            private set { Set(ref _nowArtist, value); }
        }

        public string NowDevice
        {
            get { return _nowDevice; }
            private set { Set(ref _nowDevice, value); }
        }

        public string NowImage
        {
            get { return _nowImage; }
            private set { Set(ref _nowImage, value); }
        }

        public void ShowPlayer(PlayerService player)
        {
            var track = player.Track;
            HasTrack = track != null;
            if (track == null) return;
            NowTitle = track.Name;
            NowArtist = track.ArtistNames;
            NowImage = track.Artwork.Pick(300);
            var device = player.State.Device == null ? "" : player.State.Device.Name;
            NowDevice = Texts.Format(player.IsPlaying ? "PlaysOn" : "PausedOn", device);
        }

        public void ShowRecent(IList<PlayedTrack> history)
        {
            var items = history.Take(RecentLimit).Select(p => CoverItem.From(p.Track.Album)).ToList();
            // The same list again must not make the tiles blink.
            if (items.Select(i => i.Uri).SequenceEqual(Recent.Select(i => i.Uri))) return;
            Recent.Clear();
            foreach (var item in items) Recent.Add(item);
        }
    }
}
