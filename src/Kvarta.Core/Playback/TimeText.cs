using System;

namespace Kvarta.Core.Playback
{
    public static class TimeText
    {
        /// <summary>3:07, or 1:02:09 for long recordings.</summary>
        public static string Of(int milliseconds)
        {
            var time = TimeSpan.FromSeconds(Math.Max(0, milliseconds) / 1000);
            return time.TotalHours >= 1
                ? string.Format("{0}:{1:00}:{2:00}", (int)time.TotalHours, time.Minutes, time.Seconds)
                : string.Format("{0}:{1:00}", time.Minutes, time.Seconds);
        }
    }
}
