namespace Kvarta.Core.Platform
{
    /// <summary>Messages between the app and the lock screen task.</summary>
    public static class RemoteProtocol
    {
        public const string StopKey = "stop";
        public const string TitleKey = "title";
        public const string ArtistKey = "artist";
        public const string PlayingKey = "playing";

        /// <summary>Sent back to the app after a button has been pressed.</summary>
        public const string RefreshKey = "refresh";
    }
}
