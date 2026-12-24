using Kvarta.Core.Api;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Kvarta.Common
{
    /// <summary>Shows the current song on the app's tile.</summary>
    public static class LiveTile
    {
        private static string _shown;

        public static void Update(Track track)
        {
            if (track == null || track.Uri == _shown) return;
            _shown = track.Uri;

            var image = track.Artwork.Pick(200);
            var wide = Fill(TileTemplateType.TileWide310x150PeekImage02, image,
                track.Name, track.ArtistNames, track.AlbumName);
            var square = Fill(TileTemplateType.TileSquare150x150PeekImageAndText02, image,
                track.Name, track.ArtistNames);

            // One notification carries both sizes.
            var node = wide.ImportNode(square.GetElementsByTagName("binding").Item(0), true);
            wide.GetElementsByTagName("visual").Item(0).AppendChild(node);
            TileUpdateManager.CreateTileUpdaterForApplication().Update(new TileNotification(wide));
        }

        public static void Clear()
        {
            _shown = null;
            TileUpdateManager.CreateTileUpdaterForApplication().Clear();
        }

        private static XmlDocument Fill(TileTemplateType type, string image, params string[] lines)
        {
            var xml = TileUpdateManager.GetTemplateContent(type);
            var texts = xml.GetElementsByTagName("text");
            for (uint i = 0; i < texts.Length && i < lines.Length; i++)
            {
                texts.Item(i).AppendChild(xml.CreateTextNode(lines[(int)i] ?? ""));
            }
            if (image != null)
            {
                ((XmlElement)xml.GetElementsByTagName("image").Item(0)).SetAttribute("src", image);
            }
            return xml;
        }
    }
}
