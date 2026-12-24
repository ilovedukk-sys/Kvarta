using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Common;
using Kvarta.Core.Pairing;
using Windows.ApplicationModel;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Pages
{
    /// <summary>Reads the QR code from the computer screen.</summary>
    public sealed partial class ScanPage : PageBase
    {
        private const double LongestSide = 1200;
        private MediaCapture _camera;

        public ScanPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            Application.Current.Suspending += OnSuspending;
            Application.Current.Resuming += OnResuming;
            Run(ScanAsync);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            Application.Current.Suspending -= OnSuspending;
            Application.Current.Resuming -= OnResuming;
            base.OnNavigatedFrom(e);
            CloseCamera();
        }

        private void OnSuspending(object sender, SuspendingEventArgs e)
        {
            // The camera must be free before the app goes to the background.
            CloseCamera();
        }

        private void OnResuming(object sender, object e)
        {
            Run(ScanAsync);
        }

        private async Task ScanAsync(CancellationToken token)
        {
            MediaCapture camera;
            try
            {
                camera = await OpenCameraAsync();
            }
            catch (Exception)
            {
                CloseCamera();
                Notice.Show(Texts.Get("ErrorCamera"));
                return;
            }

            var otherCodeReported = false;
            for (var attempt = 0; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                if (camera != _camera) return;

                string text;
                try
                {
                    if (attempt % 3 == 0) await FocusAsync(camera);
                    text = await ReadCodeAsync(camera);
                }
                catch (Exception)
                {
                    if (camera != _camera) return; // Closed in the middle of a shot.
                    await Task.Delay(300, token);
                    continue;
                }

                var data = PairingData.Parse(text);
                if (data != null)
                {
                    token.ThrowIfCancellationRequested();
                    ((App)Application.Current).CompleteSignIn(data);
                    return;
                }
                if (text != null && !otherCodeReported)
                {
                    otherCodeReported = true;
                    Notice.Show(Texts.Get("ErrorOtherCode"));
                }
                await Task.Delay(150, token);
            }
        }

        private async Task<MediaCapture> OpenCameraAsync()
        {
            var cameras = await DeviceInformation.FindAllAsync(DeviceClass.VideoCapture);
            var back = cameras.FirstOrDefault(c => c.EnclosureLocation != null &&
                                                   c.EnclosureLocation.Panel == Windows.Devices.Enumeration.Panel.Back)
                       ?? cameras.First();

            var camera = new MediaCapture();
            _camera = camera;
            await camera.InitializeAsync(new MediaCaptureInitializationSettings
            {
                VideoDeviceId = back.Id,
                StreamingCaptureMode = StreamingCaptureMode.Video
            });
            await ChooseResolutionAsync(camera);
            camera.SetPreviewRotation(VideoRotation.Clockwise90Degrees);
            Preview.Source = camera;
            await camera.StartPreviewAsync();
            return camera;
        }

        /// <summary>A full-size photo would take seconds. The smallest one with enough detail is plenty.</summary>
        private static async Task ChooseResolutionAsync(MediaCapture camera)
        {
            var controller = camera.VideoDeviceController;
            var sizes = controller.GetAvailableMediaStreamProperties(MediaStreamType.Photo);
            var best = sizes
                .Select(p => new { Properties = p, Width = WidthOf(p) })
                .Where(p => p.Width >= 1024)
                .OrderBy(p => p.Width)
                .FirstOrDefault();
            if (best != null) await controller.SetMediaStreamPropertiesAsync(MediaStreamType.Photo, best.Properties);
        }

        private static uint WidthOf(IMediaEncodingProperties properties)
        {
            var image = properties as ImageEncodingProperties;
            if (image != null) return Math.Max(image.Width, image.Height);
            var video = properties as VideoEncodingProperties;
            return video == null ? 0 : Math.Max(video.Width, video.Height);
        }

        private static async Task FocusAsync(MediaCapture camera)
        {
            var focus = camera.VideoDeviceController.FocusControl;
            if (focus.Supported) await focus.FocusAsync();
        }

        private static async Task<string> ReadCodeAsync(MediaCapture camera)
        {
            using (var stream = new InMemoryRandomAccessStream())
            {
                await camera.CapturePhotoToStreamAsync(ImageEncodingProperties.CreateJpeg(), stream);
                stream.Seek(0);
                var decoder = await BitmapDecoder.CreateAsync(stream);
                var scale = Math.Min(1, LongestSide / Math.Max(decoder.PixelWidth, decoder.PixelHeight));
                var width = (uint)(decoder.PixelWidth * scale);
                var height = (uint)(decoder.PixelHeight * scale);
                var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                    new BitmapTransform { ScaledWidth = width, ScaledHeight = height },
                    ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
                var bytes = pixels.DetachPixelData();
                return await Task.Run(() => QrReader.Read(bytes, (int)width, (int)height));
            }
        }

        private void CloseCamera()
        {
            var camera = _camera;
            _camera = null;
            if (camera == null) return;
            Preview.Source = null;
            camera.Dispose();
        }
    }
}
