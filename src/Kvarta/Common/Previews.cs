using System.Collections.Generic;

namespace Kvarta.Common
{
    /// <summary>Remembers what was tapped, so the next page shows its title and cover before anything is loaded.</summary>
    public static class Previews
    {
        private const int Limit = 60;
        private static readonly Dictionary<string, CoverItem> Known = new Dictionary<string, CoverItem>();

        public static void Remember(CoverItem item)
        {
            if (Known.Count >= Limit) Known.Clear();
            Known[item.Uri] = item;
        }

        public static CoverItem Find(string uri)
        {
            CoverItem item;
            return Known.TryGetValue(uri, out item) ? item : null;
        }
    }
}
