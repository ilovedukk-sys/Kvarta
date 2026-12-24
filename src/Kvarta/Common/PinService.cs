using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Library;
using Newtonsoft.Json;
using Windows.Storage;
using Windows.UI.StartScreen;

namespace Kvarta.Common
{
    /// <summary>What the user pinned to the app's first screen and to the phone's Start screen.</summary>
    public sealed class PinService
    {
        private const string FileName = "pins.json";
        private readonly IFileStore _files;

        public PinService(IFileStore files)
        {
            _files = files;
            Items = new ObservableCollection<CoverItem>();
        }

        public ObservableCollection<CoverItem> Items { get; private set; }

        public async Task LoadAsync()
        {
            var text = await _files.ReadAsync(FileName);
            if (text == null || Items.Count > 0) return;
            try
            {
                foreach (var item in JsonConvert.DeserializeObject<List<CoverItem>>(text)) Items.Add(item);
            }
            catch (JsonException)
            {
                // A damaged file only means that the pins are lost.
            }
        }

        public bool Contains(string uri)
        {
            return Items.Any(i => i.Uri == uri);
        }

        public Task ToggleAsync(CoverItem item)
        {
            var pinned = Items.FirstOrDefault(i => i.Uri == item.Uri);
            if (pinned != null) Items.Remove(pinned);
            else Items.Insert(0, item);
            return _files.WriteAsync(FileName, JsonConvert.SerializeObject(Items));
        }

        public async Task ClearAsync()
        {
            Items.Clear();
            await _files.ClearAsync();
        }

        /// <summary>Asks the system to add a tile. The cover is saved because tiles need a local picture.</summary>
        public async Task PinToStartAsync(CoverItem item, CancellationToken token)
        {
            var id = item.Uri.Replace(':', '.');
            var logo = new Uri("ms-appx:///Assets/Square150x150Logo.png");
            if (item.Image != null)
            {
                var bytes = await Artwork.DownloadAsync(new Uri(item.Image), token);
                var folder = await ApplicationData.Current.LocalFolder
                    .CreateFolderAsync("tiles", CreationCollisionOption.OpenIfExists);
                var file = await folder.CreateFileAsync(id + ".jpg", CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteBytesAsync(file, bytes);
                logo = new Uri("ms-appdata:///local/tiles/" + id + ".jpg");
            }
            var tile = new SecondaryTile(id, item.Title, item.Uri, logo, TileSize.Square150x150);
            tile.VisualElements.ShowNameOnSquare150x150Logo = true;
            await tile.RequestCreateAsync();
        }
    }
}
