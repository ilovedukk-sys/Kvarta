using Kvarta.Common;
using Windows.ApplicationModel;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    public sealed partial class SettingsPage : PageBase
    {
        public SettingsPage()
        {
            InitializeComponent();
            ScreenSwitch.IsOn = Settings.KeepScreenOn;
            LockSwitch.IsOn = Settings.LockScreenButtons;
            var version = Package.Current.Id.Version;
            VersionText.Text = Texts.Format("Version", version.Major + "." + version.Minor + "." + version.Build);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            var expires = Services.Auth.SignInExpiresUtc;
            if (expires != null) ExpiresText.Text = Texts.Format("SignInExpires", expires.Value.ToLocalTime().ToString("d"));
            Run(async token =>
            {
                var me = await Services.Client.GetMeAsync(token);
                NameText.Text = me.DisplayName ?? me.Id;
            });
        }

        private void OnScreen(object sender, RoutedEventArgs e)
        {
            Settings.KeepScreenOn = ScreenSwitch.IsOn;
        }

        private void OnLock(object sender, RoutedEventArgs e)
        {
            if (Settings.LockScreenButtons == LockSwitch.IsOn) return;
            Settings.LockScreenButtons = LockSwitch.IsOn;
            if (LockSwitch.IsOn) LockScreenRemote.Update(Services.Player);
            else LockScreenRemote.Stop();
        }

        private void OnSignOut(object sender, RoutedEventArgs e)
        {
            ((App)Application.Current).SignOut();
        }
    }
}
