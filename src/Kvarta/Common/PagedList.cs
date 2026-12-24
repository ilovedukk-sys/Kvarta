using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Windows.Foundation;
using Windows.UI.Xaml.Data;

namespace Kvarta.Common
{
    /// <summary>A list that loads the next page when the user scrolls to its end.</summary>
    public sealed class PagedList<TItem, TView> : ObservableCollection<TView>, ISupportIncrementalLoading
    {
        private readonly Func<int, CancellationToken, Task<Page<TItem>>> _load;
        private readonly Func<TItem, TView> _view;
        private readonly int _pageSize;
        private int _offset;
        private bool _hasMore = true;
        private bool _loading;

        public PagedList(int pageSize, Func<int, CancellationToken, Task<Page<TItem>>> load, Func<TItem, TView> view)
        {
            _pageSize = pageSize;
            _load = load;
            _view = view;
        }

        /// <summary>Raised after the first page, whether it has anything or not.</summary>
        public event EventHandler FirstPageLoaded;

        public event EventHandler<LoadFailure> Failed;

        public bool HasMoreItems
        {
            get { return _hasMore; }
        }

        /// <summary>Puts in a page received together with something else.</summary>
        public void Seed(Page<TItem> page)
        {
            Append(page);
        }

        public IAsyncOperation<LoadMoreItemsResult> LoadMoreItemsAsync(uint count)
        {
            return AsyncInfo.Run(token => LoadNextAsync(token));
        }

        public async Task<LoadMoreItemsResult> LoadNextAsync(CancellationToken token)
        {
            var before = Count;
            if (_loading || !_hasMore) return new LoadMoreItemsResult();
            _loading = true;
            try
            {
                using (Busy.Show()) Append(await _load(_offset, token));
            }
            catch (OperationCanceledException)
            {
                // The list has gone from the screen. It will ask again when it is back.
            }
            catch (Exception error)
            {
                // Without this the list would keep asking in a loop.
                _hasMore = false;
                var handler = Failed;
                if (handler != null) handler(this, new LoadFailure(error));
            }
            finally
            {
                _loading = false;
            }
            return new LoadMoreItemsResult { Count = (uint)Math.Max(0, Count - before) };
        }

        private void Append(Page<TItem> page)
        {
            var first = _offset == 0;
            _offset += _pageSize;
            _hasMore = page.Next != null;
            foreach (var item in page.Items.Select(_view)) Add(item);
            var handler = FirstPageLoaded;
            if (first && handler != null) handler(this, EventArgs.Empty);
        }
    }

    public sealed class LoadFailure
    {
        public LoadFailure(Exception error)
        {
            Error = error;
        }

        public Exception Error { get; private set; }
    }
}
