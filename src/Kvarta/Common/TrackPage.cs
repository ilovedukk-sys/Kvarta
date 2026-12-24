using System;
using System.Linq;
using System.Threading.Tasks;
using Kvarta.Controls;
using Kvarta.Core.Api;

namespace Kvarta.Common
{
    /// <summary>A page with songs. Decides what each menu item does.</summary>
    public class TrackPage : PageBase
    {
        /// <param name="play">How a tapped song starts on this page.</param>
        protected void Handle(TrackAction action, Func<Track, Task> play)
        {
            var track = action.Row.Track;
            switch (action.Kind)
            {
                case TrackActionKind.Play:
                    Command(() => play(track));
                    break;
                case TrackActionKind.Enqueue:
                    Command(async () =>
                    {
                        await Services.Player.EnqueueAsync(track);
                        Notice.Show(Texts.Get("Enqueued"));
                    });
                    break;
                case TrackActionKind.Save:
                    Run(async token =>
                    {
                        await Services.Library.SaveAsync(track.Uri, true, token);
                        Notice.Show(Texts.Get("Saved"));
                    });
                    break;
                case TrackActionKind.OpenAlbum:
                    Open(CoverItem.From(track.Album));
                    break;
                case TrackActionKind.OpenArtist:
                    Open(CoverItem.From(track.Artists.First(a => a.Id != null)));
                    break;
            }
        }
    }
}
