using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Net;
using Windows.Storage.Streams;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

namespace Kvarta.Common
{
    /// <summary>
    /// Shows a cover by its address. The system loader comes first because it caches pictures.
    /// If the phone does not trust a picture server, the app's own connection is used instead.
    /// </summary>
    public class Artwork : DependencyObject
    {
        private static readonly HashSet<string> OwnConnectionHosts = new HashSet<string>();

        public static readonly DependencyProperty UrlProperty = DependencyProperty.RegisterAttached(
            "Url", typeof(string), typeof(Artwork), new PropertyMetadata(null, OnUrlChanged));

        public static string GetUrl(DependencyObject image)
        {
            return (string)image.GetValue(UrlProperty);
        }

        public static void SetUrl(DependencyObject image, string value)
        {
            image.SetValue(UrlProperty, value);
        }

        private static void OnUrlChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var image = (Image)sender;
            image.Source = null;
            Uri address;
            if (!Uri.TryCreate(e.NewValue as string, UriKind.Absolute, out address)) return;

            if (OwnConnectionHosts.Contains(address.Host))
            {
                LoadOverOwnConnection(image, address);
                return;
            }
            var bitmap = new BitmapImage();
            bitmap.ImageFailed += (s, a) => LoadOverOwnConnection(image, address);
            bitmap.UriSource = address;
            image.Source = bitmap;
        }

        private static async void LoadOverOwnConnection(Image image, Uri address)
        {
            if (address.Scheme != "https") return;
            try
            {
                var bytes = await DownloadAsync(address, CancellationToken.None);
                OwnConnectionHosts.Add(address.Host);
                if (GetUrl(image) != address.OriginalString) return;
                using (var stream = new InMemoryRandomAccessStream())
                {
                    await stream.WriteAsync(bytes.AsBuffer());
                    stream.Seek(0);
                    var bitmap = new BitmapImage();
                    await bitmap.SetSourceAsync(stream);
                    if (GetUrl(image) == address.OriginalString) image.Source = bitmap;
                }
            }
            catch (Exception)
            {
                // A missing cover is not worth a message.
            }
        }

        public static async Task<byte[]> DownloadAsync(Uri address, CancellationToken token)
        {
            var response = await Services.Http.SendAsync(new HttpRequest("GET", address), token);
            if (!response.IsSuccess) throw new NetworkException("HTTP " + response.Status, null);
            return response.Body;
        }
    }
}
