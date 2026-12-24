using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Common;
using Kvarta.Core.Api;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    /// <summary>Where the music plays: any device with Spotify open under the same account.</summary>
    public sealed partial class DevicesPage : PageBase
    {
        private readonly SettledValue _volume;

        public DevicesPage()
        {
            InitializeComponent();
            _volume = new SettledValue(Volume, percent => Command(() => Services.Player.SetVolumeAsync(percent)));
        }

        /// <summary>What the user wanted to play when no device was ready. Repeated on the chosen one.</summary>
        public static Func<Task> Pending { get; set; }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            Run(LoadAsync);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            Pending = null;
            base.OnNavigatedFrom(e);
        }

        private async Task LoadAsync(CancellationToken token)
        {
            var devices = await Services.Client.GetDevicesAsync(token);
            token.ThrowIfCancellationRequested();
            Devices.ItemsSource = devices.Select(d => new DeviceRow(d)).ToList();

            var active = devices.FirstOrDefault(d => d.IsActive);
            var hasVolume = active != null && active.SupportsVolume && active.VolumePercent != null;
            VolumeBox.Visibility = hasVolume ? Visibility.Visible : Visibility.Collapsed;
            if (hasVolume) _volume.Show(active.VolumePercent.Value, 100);
        }

        private void OnRefresh(object sender, RoutedEventArgs e)
        {
            Run(LoadAsync);
        }

        private void OnDevice(object sender, ItemClickEventArgs e)
        {
            var row = (DeviceRow)e.ClickedItem;
            if (!row.CanUse)
            {
                Notice.Show(Texts.Get("ErrorDeviceLocked"));
                return;
            }
            var pending = Pending;
            Run(async token =>
            {
                if (pending != null)
                {
                    Services.Player.PreferredDeviceId = row.Device.Id;
                    await pending();
                }
                else
                {
                    await Services.Player.TransferAsync(row.Device);
                }
                if (!token.IsCancellationRequested && Frame.CanGoBack) Frame.GoBack();
            });
        }
    }

    public sealed class DeviceRow
    {
        public DeviceRow(Device device)
        {
            Device = device;
            var kind = Texts.Get("Device" + device.Type);
            Kind = string.IsNullOrEmpty(kind) ? device.Type : kind;
        }

        public Device Device { get; private set; }
        public string Kind { get; private set; }

        public string Name
        {
            get { return Device.Name; }
        }

        public bool IsActive
        {
            get { return Device.IsActive; }
        }

        public bool CanUse
        {
            get { return Device.Id != null && !Device.IsRestricted; }
        }
    }
}
