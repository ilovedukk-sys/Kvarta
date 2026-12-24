using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace Kvarta.Core.Api
{
    public sealed class Image
    {
        [JsonProperty("url")] public string Url { get; set; }
        [JsonProperty("width")] public int? Width { get; set; }
        [JsonProperty("height")] public int? Height { get; set; }
    }

    public static class ImageExtensions
    {
        /// <summary>The smallest picture that still covers the wanted width, to save memory and traffic.</summary>
        public static string Pick(this IList<Image> images, int width)
        {
            if (images == null || images.Count == 0) return null;
            var fitting = images.Where(i => i.Width >= width).OrderBy(i => i.Width).FirstOrDefault();
            return (fitting ?? images.OrderByDescending(i => i.Width ?? int.MaxValue).First()).Url;
        }
    }

    public abstract class Entity
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("uri")] public string Uri { get; set; }
    }

    public sealed class Artist : Entity
    {
        [JsonProperty("images")] public List<Image> Images { get; set; }
    }

    public sealed class Album : Entity
    {
        [JsonProperty("album_type")] public string AlbumType { get; set; }
        [JsonProperty("total_tracks")] public int TotalTracks { get; set; }
        [JsonProperty("release_date")] public string ReleaseDate { get; set; }
        [JsonProperty("images")] public List<Image> Images { get; set; }
        [JsonProperty("artists")] public List<Artist> Artists { get; set; }
        [JsonProperty("tracks")] public Page<Track> Tracks { get; set; }

        [JsonIgnore]
        public string ArtistNames
        {
            get { return Artists.JoinNames(); }
        }

        [JsonIgnore]
        public string Year
        {
            get { return ReleaseDate != null && ReleaseDate.Length >= 4 ? ReleaseDate.Substring(0, 4) : ""; }
        }
    }

    public sealed class Show : Entity
    {
        [JsonProperty("images")] public List<Image> Images { get; set; }
    }

    /// <summary>A track or a podcast episode: players return both in the same place.</summary>
    public sealed class Track : Entity
    {
        [JsonProperty("type")] public string Type { get; set; }
        [JsonProperty("duration_ms")] public int DurationMs { get; set; }
        [JsonProperty("track_number")] public int TrackNumber { get; set; }
        [JsonProperty("disc_number")] public int DiscNumber { get; set; }
        [JsonProperty("explicit")] public bool Explicit { get; set; }
        [JsonProperty("is_playable")] public bool? IsPlayable { get; set; }
        [JsonProperty("is_local")] public bool IsLocal { get; set; }
        [JsonProperty("artists")] public List<Artist> Artists { get; set; }
        [JsonProperty("album")] public Album Album { get; set; }
        [JsonProperty("show")] public Show Show { get; set; }
        [JsonProperty("images")] public List<Image> Images { get; set; }

        [JsonIgnore]
        public string ArtistNames
        {
            get { return Show != null ? Show.Name : Artists.JoinNames(); }
        }

        [JsonIgnore]
        public string AlbumName
        {
            get { return Album != null ? Album.Name : ""; }
        }

        [JsonIgnore]
        public IList<Image> Artwork
        {
            get { return Images ?? (Album != null ? Album.Images : null) ?? (Show != null ? Show.Images : null); }
        }

        [JsonIgnore]
        public bool CanPlay
        {
            get { return !IsLocal && IsPlayable != false && Uri != null; }
        }
    }

    public sealed class Owner
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("display_name")] public string DisplayName { get; set; }
    }

    public sealed class Total
    {
        [JsonProperty("total")] public int Count { get; set; }
    }

    public sealed class Playlist : Entity
    {
        [JsonProperty("description")] public string Description { get; set; }
        [JsonProperty("images")] public List<Image> Images { get; set; }
        [JsonProperty("owner")] public Owner Owner { get; set; }
        [JsonProperty("items")] public Total Items { get; set; }

        [JsonIgnore]
        public string OwnerName
        {
            get { return Owner == null ? "" : Owner.DisplayName ?? Owner.Id; }
        }
    }

    public sealed class PlaylistEntry
    {
        [JsonProperty("item")] public Track Item { get; set; }
    }

    public sealed class SavedAlbum
    {
        [JsonProperty("album")] public Album Album { get; set; }
    }

    public sealed class SavedTrack
    {
        [JsonProperty("track")] public Track Track { get; set; }
    }

    public sealed class Page<T>
    {
        public Page()
        {
            Items = new List<T>();
        }

        [JsonProperty("items")] public List<T> Items { get; set; }
        [JsonProperty("total")] public int Total { get; set; }
        [JsonProperty("offset")] public int Offset { get; set; }
        [JsonProperty("next")] public string Next { get; set; }
        [JsonProperty("cursors")] public Cursors Cursors { get; set; }
    }

    public sealed class Cursors
    {
        [JsonProperty("after")] public string After { get; set; }
    }

    public sealed class FollowedArtists
    {
        [JsonProperty("artists")] public Page<Artist> Artists { get; set; }
    }

    public sealed class SearchResults
    {
        [JsonProperty("tracks")] public Page<Track> Tracks { get; set; }
        [JsonProperty("artists")] public Page<Artist> Artists { get; set; }
        [JsonProperty("albums")] public Page<Album> Albums { get; set; }
        [JsonProperty("playlists")] public Page<Playlist> Playlists { get; set; }
    }

    public sealed class Device
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("type")] public string Type { get; set; }
        [JsonProperty("is_active")] public bool IsActive { get; set; }
        [JsonProperty("is_restricted")] public bool IsRestricted { get; set; }
        [JsonProperty("volume_percent")] public int? VolumePercent { get; set; }
        [JsonProperty("supports_volume")] public bool SupportsVolume { get; set; }
    }

    public sealed class DeviceList
    {
        [JsonProperty("devices")] public List<Device> Devices { get; set; }
    }

    public sealed class PlayContext
    {
        [JsonProperty("type")] public string Type { get; set; }
        [JsonProperty("uri")] public string Uri { get; set; }
    }

    public sealed class PlaybackState
    {
        [JsonProperty("device")] public Device Device { get; set; }
        [JsonProperty("repeat_state")] public string Repeat { get; set; }
        [JsonProperty("shuffle_state")] public bool Shuffle { get; set; }
        [JsonProperty("context")] public PlayContext Context { get; set; }
        [JsonProperty("progress_ms")] public int? ProgressMs { get; set; }
        [JsonProperty("is_playing")] public bool IsPlaying { get; set; }
        [JsonProperty("item")] public Track Item { get; set; }
    }

    public sealed class PlayQueue
    {
        [JsonProperty("currently_playing")] public Track Current { get; set; }
        [JsonProperty("queue")] public List<Track> Next { get; set; }
    }

    public sealed class PlayedTrack
    {
        [JsonProperty("track")] public Track Track { get; set; }
        [JsonProperty("context")] public PlayContext Context { get; set; }
    }

    public sealed class UserProfile
    {
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("display_name")] public string DisplayName { get; set; }
    }

    public static class ArtistExtensions
    {
        public static string JoinNames(this IEnumerable<Artist> artists)
        {
            return artists == null ? "" : string.Join(", ", artists.Select(a => a.Name));
        }
    }
}
