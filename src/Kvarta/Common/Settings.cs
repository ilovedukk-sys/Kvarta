using Windows.Storage;

namespace Kvarta.Common
{
    /// <summary>User preferences.</summary>
    public static class Settings
    {
        public static bool KeepScreenOn
        {
            get { return Read("keepScreenOn", false); }
            set { Write("keepScreenOn", value); }
        }

        /// <summary>Off by default: the buttons cost battery and stop other music on the phone.</summary>
        public static bool LockScreenButtons
        {
            get { return Read("lockScreenButtons", false); }
            set { Write("lockScreenButtons", value); }
        }

        public static string LastDeviceId
        {
            get { return Read<string>("lastDevice", null); }
            set { Write("lastDevice", value); }
        }

        private static T Read<T>(string key, T fallback)
        {
            var value = ApplicationData.Current.LocalSettings.Values[key];
            return value is T ? (T)value : fallback;
        }

        private static void Write(string key, object value)
        {
            ApplicationData.Current.LocalSettings.Values[key] = value;
        }
    }
}
