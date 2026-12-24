using System;
using System.Linq;
using Kvarta.Common;
using Kvarta.Core.Api;
using Kvarta.Core.Playback;
using Windows.System.Display;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    public sealed partial class PlayerPage : PageBase
    {
        private const double SwipeDistance = 70;

        private readonly DispatcherTimer _clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly SettledValue _progress;
        private DisplayRequest _screen;
        private string _shownUri;
        private bool _saved;

        public PlayerPage()
        {
            InitializeComponent();
            _progress = new SettledValue(Progress, seconds => Command(() => Services.Player.SeekAsync(seconds * 1000)));
            _clock.Tick += (s, e) => ShowPosition();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            Services.Player.Changed += OnPlayerChanged;
            ShowScreenOption();
            Show();
            _clock.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _clock.Stop();
            Services.Player.Changed -= OnPlayerChanged;
            HoldScreen(false);
            base.OnNavigatedFrom(e);
        }

        private void OnPlayerChanged(object sender, EventArgs e)
        {
            Show();
        }

        private void Show()
        {
            var player = Services.Player;
            var track = player.Track;
            if (track == null)
            {
                TitleText.Text = Texts.Get("NothingPlaysShort");
                return;
            }

            PlayIcon.Visibility = player.IsPlaying ? Visibility.Collapsed : Visibility.Visible;
            PauseIcon.Visibility = player.IsPlaying ? Visibility.Visible : Visibility.Collapsed;
            Mark(ShuffleIcon, ShuffleMark, player.State.Shuffle);
            var repeat = player.State.Repeat;
            Mark(RepeatIcon, RepeatMark, repeat == "context" || repeat == "track");
            RepeatOneText.Visibility = repeat == "track" ? Visibility.Visible : Visibility.Collapsed;
            HoldScreen(Settings.KeepScreenOn && player.IsPlaying);
            ShowPosition();

            if (track.Uri == _shownUri) return;
            _shownUri = track.Uri;
            CoverShift.X = 0;
            ArtistText.Text = track.ArtistNames.ToUpper();
            AlbumText.Text = track.AlbumName;
            TitleText.Text = track.Name ?? "";
            NextText.Text = "";
            Artwork.SetUrl(Cover, track.Artwork.Pick(480));
            LoadDetails(track);
        }

        private static void Mark(UIElement icon, UIElement mark, bool on)
        {
            icon.Opacity = on ? 1 : 0.5;
            mark.Opacity = on ? 1 : 0;
        }

        private void LoadDetails(Track track)
        {
            SaveButton.IsEnabled = false;
            ShowSaved(false);
            Run(async token =>
            {
                var queue = await Services.Client.GetQueueAsync(token);
                if (track.Uri != _shownUri) return;
                var next = queue == null || queue.Next == null ? null : queue.Next.FirstOrDefault(t => t != null);
                NextText.Text = next == null ? "" : Texts.Format("NextSong", next.Name);

                if (track.IsLocal) return;
                var saved = await Services.Client.IsSavedAsync(track.Uri, token);
                if (track.Uri != _shownUri) return;
                ShowSaved(saved);
                SaveButton.IsEnabled = true;
            });
        }

        private void ShowPosition()
        {
            var track = Services.Player.Track;
            if (track == null) return;
            var position = Services.Player.Position;
            _progress.Show(position / 1000, track.DurationMs / 1000);
            if (_progress.IsBusy) position = (int)Progress.Value * 1000;
            ElapsedText.Text = TimeText.Of(position);
            RemainingText.Text = "-" + TimeText.Of(track.DurationMs - position);
        }

        private void ShowSaved(bool saved)
        {
            _saved = saved;
            SaveButton.Icon = new SymbolIcon(saved ? Symbol.Remove : Symbol.Add);
            SaveButton.Label = Texts.Get(saved ? "CommandUnsave" : "CommandSave");
        }

        // Buttons ------------------------------------------------------------

        private void OnToggle(object sender, RoutedEventArgs e)
        {
            Command(Services.Player.ToggleAsync);
        }

        private void OnNext(object sender, RoutedEventArgs e)
        {
            Command(Services.Player.NextAsync);
        }

        private void OnPrevious(object sender, RoutedEventArgs e)
        {
            Command(Services.Player.PreviousAsync);
        }

        private void OnShuffle(object sender, RoutedEventArgs e)
        {
            Command(Services.Player.ToggleShuffleAsync);
        }

        private void OnRepeat(object sender, RoutedEventArgs e)
        {
            Command(Services.Player.CycleRepeatAsync);
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            var uri = _shownUri;
            var wanted = !_saved;
            Run(async token =>
            {
                await Services.Library.SaveAsync(uri, wanted, token);
                if (uri == _shownUri) ShowSaved(wanted);
            });
        }

        private void OnQueue(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(QueuePage));
        }

        private void OnDevices(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(DevicesPage));
        }

        private void OnArtist(object sender, RoutedEventArgs e)
        {
            var track = Services.Player.Track;
            var artist = track == null || track.Artists == null
                ? null
                : track.Artists.FirstOrDefault(a => a.Id != null);
            if (artist != null) Open(CoverItem.From(artist));
        }

        private void OnAlbum(object sender, RoutedEventArgs e)
        {
            var track = Services.Player.Track;
            if (track != null && track.Album != null && track.Album.Id != null) Open(CoverItem.From(track.Album));
        }

        // Swiping the cover --------------------------------------------------

        private void OnCoverMoved(object sender, ManipulationDeltaRoutedEventArgs e)
        {
            CoverShift.X += e.Delta.Translation.X;
        }

        private void OnCoverReleased(object sender, ManipulationCompletedRoutedEventArgs e)
        {
            var distance = CoverShift.X;
            CoverShift.X = 0;
            if (distance < -SwipeDistance) Command(Services.Player.NextAsync);
            else if (distance > SwipeDistance) Command(Services.Player.PreviousAsync);
        }

        // Screen -------------------------------------------------------------

        private void OnKeepScreenOn(object sender, RoutedEventArgs e)
        {
            Settings.KeepScreenOn = !Settings.KeepScreenOn;
            ShowScreenOption();
            HoldScreen(Settings.KeepScreenOn && Services.Player.IsPlaying);
        }

        private void ShowScreenOption()
        {
            ScreenButton.Label = Texts.Get(Settings.KeepScreenOn ? "ScreenMayTurnOff" : "ScreenStaysOn");
        }

        private void HoldScreen(bool on)
        {
            if (on && _screen == null)
            {
                _screen = new DisplayRequest();
                _screen.RequestActive();
            }
            else if (!on && _screen != null)
            {
                _screen.RequestRelease();
                _screen = null;
            }
        }
    }
}
