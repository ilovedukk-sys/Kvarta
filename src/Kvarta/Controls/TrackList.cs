using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using Kvarta.Common;
using Kvarta.Core.Api;
using Windows.UI.Input;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace Kvarta.Controls
{
    public sealed class TrackAction
    {
        public TrackAction(TrackActionKind kind, TrackRow row)
        {
            Kind = kind;
            Row = row;
        }

        public TrackActionKind Kind { get; private set; }
        public TrackRow Row { get; private set; }
    }

    public enum TrackActionKind
    {
        Play,
        Enqueue,
        Save,
        OpenAlbum,
        OpenArtist
    }

    /// <summary>A list of songs: marks the one that plays, opens a menu on a long press.</summary>
    public sealed class TrackList : ListView
    {
        private INotifyCollectionChanged _watched;

        public TrackList()
        {
            SelectionMode = ListViewSelectionMode.None;
            IsItemClickEnabled = true;
            ItemClick += (s, e) => Raise(TrackActionKind.Play, (TrackRow)e.ClickedItem);
            Holding += OnHolding;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        public event EventHandler<TrackAction> Action;

        /// <summary>Use instead of ItemsSource, so that new rows are marked too.</summary>
        public void Show(object rows)
        {
            if (_watched != null) _watched.CollectionChanged -= OnRowsChanged;
            _watched = rows as INotifyCollectionChanged;
            if (_watched != null) _watched.CollectionChanged += OnRowsChanged;
            ItemsSource = rows;
            MarkCurrent();
        }

        private void OnRowsChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) Mark(e.NewItems.OfType<TrackRow>());
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            Services.Player.Changed += OnPlayerChanged;
            MarkCurrent();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            Services.Player.Changed -= OnPlayerChanged;
        }

        private void OnPlayerChanged(object sender, EventArgs e)
        {
            MarkCurrent();
        }

        private void MarkCurrent()
        {
            var rows = ItemsSource as IEnumerable<TrackRow>;
            if (rows != null) Mark(rows);
        }

        private static void Mark(IEnumerable<TrackRow> rows)
        {
            var current = Services.Player.Track;
            foreach (var row in rows) row.IsCurrent = current != null && current.Uri == row.Track.Uri;
        }

        private void OnHolding(object sender, HoldingRoutedEventArgs e)
        {
            var element = e.OriginalSource as FrameworkElement;
            var row = element == null ? null : element.DataContext as TrackRow;
            if (row == null || e.HoldingState != HoldingState.Started) return;
            e.Handled = true;
            CreateMenu(row).ShowAt(element);
        }

        private MenuFlyout CreateMenu(TrackRow row)
        {
            var menu = new MenuFlyout();
            if (row.CanPlay)
            {
                Add(menu, "MenuEnqueue", TrackActionKind.Enqueue, row);
                Add(menu, "MenuSave", TrackActionKind.Save, row);
            }
            if (HasId(row.Track.Album)) Add(menu, "MenuAlbum", TrackActionKind.OpenAlbum, row);
            if (row.Track.Artists != null && row.Track.Artists.Any(HasId))
            {
                Add(menu, "MenuArtist", TrackActionKind.OpenArtist, row);
            }
            return menu;
        }

        private static bool HasId(Entity entity)
        {
            return entity != null && entity.Id != null;
        }

        private void Add(MenuFlyout menu, string text, TrackActionKind kind, TrackRow row)
        {
            var item = new MenuFlyoutItem { Text = Texts.Get(text) };
            item.Click += (s, e) => Raise(kind, row);
            menu.Items.Add(item);
        }

        private void Raise(TrackActionKind kind, TrackRow row)
        {
            if (kind == TrackActionKind.Play && !row.CanPlay)
            {
                Notice.Show(Texts.Get("ErrorUnavailable"));
                return;
            }
            var handler = Action;
            if (handler != null) handler(this, new TrackAction(kind, row));
        }
    }
}
