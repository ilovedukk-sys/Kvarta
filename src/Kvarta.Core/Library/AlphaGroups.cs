using System;
using System.Collections.Generic;
using System.Linq;

namespace Kvarta.Core.Library
{
    /// <summary>One letter of the jump list. Empty letters stay in the list but look disabled.</summary>
    public sealed class AlphaGroup<T> : List<T>
    {
        public AlphaGroup(string key, IEnumerable<T> items) : base(items)
        {
            Key = key;
        }

        public string Key { get; private set; }

        public bool HasItems
        {
            get { return Count > 0; }
        }
    }

    public static class AlphaGroups
    {
        private const string Latin = "abcdefghijklmnopqrstuvwxyz";
        private const string Cyrillic = "абвгдежзиклмнопрстуфхцчшщэюя";
        private const string Digits = "#";
        private const string Other = "…";

        public static List<AlphaGroup<T>> Build<T>(IEnumerable<T> items, Func<T, string> name)
        {
            var byKey = items
                .GroupBy(item => KeyOf(name(item)))
                .ToDictionary(g => g.Key, g => g.OrderBy(i => SortName(name(i)), StringComparer.CurrentCultureIgnoreCase));

            var keys = new List<string> { Digits };
            keys.AddRange(Latin.Select(c => c.ToString()));
            // The second alphabet only appears for those who have something under it.
            if (byKey.Keys.Any(k => Cyrillic.Contains(k))) keys.AddRange(Cyrillic.Select(c => c.ToString()));
            if (byKey.ContainsKey(Other)) keys.Add(Other);

            return keys
                .Select(k => new AlphaGroup<T>(k, byKey.ContainsKey(k) ? byKey[k] : Enumerable.Empty<T>()))
                .ToList();
        }

        public static string KeyOf(string name)
        {
            var text = SortName(name);
            if (text.Length == 0) return Other;
            var first = char.ToLowerInvariant(text[0]);
            if (first == 'ё') first = 'е';
            if (first == 'й') first = 'и';
            if (char.IsDigit(first)) return Digits;
            var key = first.ToString();
            return Latin.Contains(key) || Cyrillic.Contains(key) ? key : Other;
        }

        private static string SortName(string name)
        {
            var text = (name ?? "").Trim().TrimStart('"', '«', '“', '\'', '(', '[', '.', '…');
            const string article = "the ";
            return text.Length > article.Length && text.StartsWith(article, StringComparison.OrdinalIgnoreCase)
                ? text.Substring(article.Length)
                : text;
        }
    }
}
