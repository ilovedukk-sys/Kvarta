using System;
using Kvarta.Common;
using Kvarta.Core.Pairing;
using Kvarta.Pages;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Graphics.Display;
using Windows.Phone.UI.Input;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Kvarta
{
    public sealed partial class App : Application
    {
        private Frame _frame;

        public App()
        {
            InitializeComponent();
            Suspending += OnSuspending;
            Resuming += OnResuming;
        }

        public CoreDispatcher Dispatcher
        {
            get { return _frame.Dispatcher; }
        }

        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            if (_frame == null) CreateFrame();

            if (!Services.Auth.IsSignedIn)
            {
                if (_frame.Content == null) _frame.Navigate(typeof(WelcomePage));
            }
            else
            {
                if (_frame.Content == null) _frame.Navigate(typeof(MainPage));
                // A tile pinned to Start carries the address of its album, artist or playlist.
                var target = PageFor(e.Arguments);
                if (target != null) _frame.Navigate(target, e.Arguments);
                Services.Player.Start();
            }
            Window.Current.Activate();
        }

        private void CreateFrame()
        {
            DisplayInformation.AutoRotationPreferences = DisplayOrientations.Portrait;
            Services.Create();
            Services.Player.Changed += OnPlayerChanged;
            Services.Auth.SignedOut += OnSignInEnded;
            HardwareButtons.BackPressed += OnBackPressed;

            _frame = new Frame { CacheSize = 3 };
            Window.Current.Content = _frame;
        }

        /// <summary>The page that shows a Spotify address, or null if the app has no such page.</summary>
        public static Type PageFor(string uri)
        {
            if (string.IsNullOrEmpty(uri)) return null;
            if (uri.StartsWith("spotify:album:", StringComparison.Ordinal) ||
                uri.StartsWith("spotify:playlist:", StringComparison.Ordinal))
            {
                return typeof(TracksPage);
            }
            return uri.StartsWith("spotify:artist:", StringComparison.Ordinal) ? typeof(ArtistPage) : null;
        }

        public static string IdOf(string uri)
        {
            return uri.Substring(uri.LastIndexOf(':') + 1);
        }

        public void CompleteSignIn(PairingData data)
        {
            Services.SignIn(data);
            StartOver(typeof(MainPage));
            Services.Player.Start();
        }

        public async void SignOut()
        {
            StartOver(typeof(WelcomePage));
            try
            {
                await Services.ForgetUserAsync();
            }
            catch (Exception error)
            {
                Notice.Show(Texts.Explain(error));
            }
        }

        private void StartOver(Type page)
        {
            // Cached pages belong to the previous user.
            _frame.CacheSize = 0;
            _frame.CacheSize = 3;
            _frame.Navigate(page);
            _frame.BackStack.Clear();
        }

        private async void OnSignInEnded(object sender, EventArgs e)
        {
            await _frame.Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
            {
                Services.Player.Stop();
                StartOver(typeof(WelcomePage));
                Notice.Show(Texts.Get("ErrorSignInEnded"));
            });
        }

        private static void OnPlayerChanged(object sender, EventArgs e)
        {
            if (Services.Player.PreferredDeviceId != null) Settings.LastDeviceId = Services.Player.PreferredDeviceId;
            LiveTile.Update(Services.Player.Track);
            LockScreenRemote.Update(Services.Player);
        }

        private void OnBackPressed(object sender, BackPressedEventArgs e)
        {
            var page = _frame.Content as PageBase;
            if (page != null && page.HandleBack())
            {
                e.Handled = true;
            }
            else if (_frame.CanGoBack)
            {
                e.Handled = true;
                _frame.GoBack();
            }
        }

        private static void OnSuspending(object sender, SuspendingEventArgs e)
        {
            Services.Player.Stop();
            Services.Http.CloseIdle();
        }

        private static void OnResuming(object sender, object e)
        {
            if (Services.Auth.IsSignedIn) Services.Player.Start();
        }
    }
}
