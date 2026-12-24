using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Newtonsoft.Json;

namespace Kvarta.Core.Library
{
    /// <summary>Small text files private to the app.</summary>
    public interface IFileStore
    {
        /// <summary>Null when the file does not exist.</summary>
        Task<string> ReadAsync(string name);
        Task WriteAsync(string name, string text);
        Task ClearAsync();
    }

    public sealed class Cached<T>
    {
        public DateTime SavedUtc { get; set; }
        public List<T> Items { get; set; }
    }

    /// <summary>
    /// The user's collection. The last loaded copy opens at once and without a network,
    /// a newer one replaces it when it arrives.
    /// </summary>
    public sealed class LibraryService
    {
        private const int MaxPages = 40;
        private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

        private readonly SpotifyClient _client;
        private readonly IFileStore _files;
        private readonly Func<DateTime> _utcNow;
        private readonly HashSet<string> _outdated = new HashSet<string>();

        public LibraryService(SpotifyClient client, IFileStore files, Func<DateTime> utcNow = null)
        {
            _client = client;
            _files = files;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public Task LoadPlaylistsAsync(Action<IList<Playlist>> show, bool force, CancellationToken token)
        {
            return LoadAsync("playlists", show, force, t => ByOffset(_client.GetPlaylistsAsync, t), token);
        }

        public Task LoadAlbumsAsync(Action<IList<Album>> show, bool force, CancellationToken token)
        {
            return LoadAsync("albums", show, force, t => ByOffset(_client.GetSavedAlbumsAsync, t), token);
        }

        public Task LoadArtistsAsync(Action<IList<Artist>> show, bool force, CancellationToken token)
        {
            return LoadAsync("artists", show, force, AllArtistsAsync, token);
        }

        public Task LoadRecentAsync(Action<IList<PlayedTrack>> show, bool force, CancellationToken token)
        {
            return LoadAsync("recent", show, force, async t => Distinct(await _client.GetRecentAsync(t)), token);
        }

        /// <summary>Adds to or removes from the collection and makes the matching list reload next time.</summary>
        public async Task SaveAsync(string uri, bool saved, CancellationToken token)
        {
            await _client.SaveAsync(uri, saved, token);
            if (uri.StartsWith("spotify:album:", StringComparison.Ordinal)) _outdated.Add("albums");
            if (uri.StartsWith("spotify:artist:", StringComparison.Ordinal)) _outdated.Add("artists");
            if (uri.StartsWith("spotify:playlist:", StringComparison.Ordinal)) _outdated.Add("playlists");
        }

        public Task ClearAsync()
        {
            return _files.ClearAsync();
        }

        private async Task LoadAsync<T>(string name, Action<IList<T>> show, bool force,
            Func<CancellationToken, Task<List<T>>> load, CancellationToken token)
        {
            var cached = await ReadAsync<T>(name);
            token.ThrowIfCancellationRequested();
            if (cached != null) show(cached.Items);

            var age = cached == null ? TimeSpan.MaxValue : _utcNow() - cached.SavedUtc;
            if (!force && !_outdated.Contains(name) && age >= TimeSpan.Zero && age < Fresh) return;

            var items = await load(token);
            token.ThrowIfCancellationRequested();
            show(items);
            _outdated.Remove(name);
            var copy = new Cached<T> { SavedUtc = _utcNow(), Items = items };
            var text = await Task.Run(() => JsonConvert.SerializeObject(copy));
            await _files.WriteAsync(name + ".json", text);
        }

        private async Task<Cached<T>> ReadAsync<T>(string name)
        {
            try
            {
                var text = await _files.ReadAsync(name + ".json");
                if (text == null) return null;
                var cached = await Task.Run(() => JsonConvert.DeserializeObject<Cached<T>>(text));
                return cached == null || cached.Items == null ? null : cached;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static async Task<List<T>> ByOffset<T>(Func<int, CancellationToken, Task<Page<T>>> load,
            CancellationToken token)
        {
            var items = new List<T>();
            for (var page = 0; page < MaxPages; page++)
            {
                var next = await load(page * SpotifyClient.PageSize, token);
                items.AddRange(next.Items);
                if (next.Next == null) break;
            }
            return items;
        }

        private async Task<List<Artist>> AllArtistsAsync(CancellationToken token)
        {
            var items = new List<Artist>();
            string after = null;
            for (var page = 0; page < MaxPages; page++)
            {
                var next = await _client.GetFollowedArtistsAsync(after, token);
                items.AddRange(next.Items);
                after = next.Cursors == null ? null : next.Cursors.After;
                if (after == null) break;
            }
            return items;
        }

        /// <summary>History repeats the same track many times, the start screen shows each album once.</summary>
        private static List<PlayedTrack> Distinct(IEnumerable<PlayedTrack> history)
        {
            return history
                .Where(p => p.Track.Album != null && p.Track.Album.Id != null)
                .GroupBy(p => p.Track.Album.Id)
                .Select(g => g.First())
                .ToList();
        }
    }
}
