using System.ComponentModel;
using System.Runtime.CompilerServices;
using Kvarta.Core.Api;
using Kvarta.Core.Playback;

namespace Kvarta.Common
{
    public abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            var handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>A line in a list of songs.</summary>
    public sealed class TrackRow : Observable
    {
        private bool _isCurrent;

        private TrackRow(Track track, string number, string subtitle)
        {
            Track = track;
            Number = number;
            Subtitle = subtitle;
            Duration = TimeText.Of(track.DurationMs);
        }

        public Track Track { get; private set; }
        public string Number { get; private set; }
        public string Subtitle { get; private set; }
        public string Duration { get; private set; }

        public string Title
        {
            get { return Track.Name; }
        }

        public bool CanPlay
        {
            get { return Track.CanPlay; }
        }

        public bool IsCurrent
        {
            get { return _isCurrent; }
            set { Set(ref _isCurrent, value); }
        }

        public static TrackRow InAlbum(Track track)
        {
            return new TrackRow(track, track.TrackNumber.ToString(), track.ArtistNames);
        }

        public static TrackRow InMix(Track track)
        {
            return new TrackRow(track, null, track.ArtistNames);
        }
    }

    /// <summary>An album, an artist or a playlist shown with its cover.</summary>
    public sealed class CoverItem
    {
        public string Uri { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Image { get; set; }

        private const int CoverWidth = 200;

        public static CoverItem From(Album album)
        {
            return new CoverItem
            {
                Uri = album.Uri,
                Title = album.Name,
                Subtitle = album.ArtistNames,
                Image = album.Images.Pick(CoverWidth)
            };
        }

        /// <summary>On the artist's own page the year says more than the artist's name.</summary>
        public static CoverItem WithYear(Album album)
        {
            var item = From(album);
            item.Subtitle = album.Year;
            return item;
        }

        public static CoverItem From(Artist artist)
        {
            return new CoverItem { Uri = artist.Uri, Title = artist.Name, Image = artist.Images.Pick(CoverWidth) };
        }

        public static CoverItem From(Playlist playlist)
        {
            return new CoverItem
            {
                Uri = playlist.Uri,
                Title = playlist.Name,
                Subtitle = playlist.OwnerName,
                Image = playlist.Images.Pick(CoverWidth)
            };
        }
    }
}
