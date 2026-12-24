using System;
using System.IO;
using System.Linq;
using Kvarta.Common;
using Kvarta.Core.Pairing;
using Kvarta.Core.Platform;
using Windows.Networking;
using Windows.Networking.Connectivity;
using Windows.Networking.Sockets;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    /// <summary>Receives the sign-in from the computer over the local network.</summary>
    public sealed partial class WifiPage : PageBase
    {
        private const string Port = "43118"; // The same number as in pair.ps1
        private const uint WifiInterface = 71; // IANA number of IEEE 802.11

        private StreamSocketListener _listener;
        private PairingExchange _exchange;

        public WifiPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            ShowNewCode();
            AddressText.Text = FindAddress() ?? Texts.Get("WifiOff");
            Run(async token =>
            {
                _listener = new StreamSocketListener();
                _listener.ConnectionReceived += OnConnection;
                await _listener.BindServiceNameAsync(Port);
            });
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            if (_listener == null) return;
            _listener.Dispose();
            _listener = null;
        }

        private void ShowNewCode()
        {
            var code = PairingBox.NewCode(new SystemEntropy());
            _exchange = new PairingExchange(code);
            CodeText.Text = code.Substring(0, 5) + "-" + code.Substring(5);
        }

        private static string FindAddress()
        {
            var address = NetworkInformation.GetHostNames().FirstOrDefault(h =>
                h.Type == HostNameType.Ipv4 && h.IPInformation != null && h.IPInformation.NetworkAdapter != null &&
                h.IPInformation.NetworkAdapter.IanaInterfaceType == WifiInterface);
            return address == null ? null : address.CanonicalName;
        }

        private async void OnConnection(StreamSocketListener sender,
            StreamSocketListenerConnectionReceivedEventArgs args)
        {
            try
            {
                PairingData data;
                using (var socket = args.Socket)
                {
                    data = await _exchange.HandleAsync(
                        socket.InputStream.AsStreamForRead(), socket.OutputStream.AsStreamForWrite());
                }
                await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    if (_listener == null) return;
                    if (data != null) ((App)Application.Current).CompleteSignIn(data);
                    else if (_exchange.IsLocked) ShowNewCode();
                });
            }
            catch (Exception)
            {
                // The computer hung up. It will show that and the user will try again.
            }
        }
    }
}
