using Kvarta.Common;
using Windows.UI.Xaml;

namespace Kvarta.Pages
{
    public sealed partial class WelcomePage : PageBase
    {
        public WelcomePage()
        {
            InitializeComponent();
        }

        private void OnScan(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(ScanPage));
        }

        private void OnWifi(object sender, RoutedEventArgs e)
        {
            Frame.Navigate(typeof(WifiPage));
        }
    }
}
