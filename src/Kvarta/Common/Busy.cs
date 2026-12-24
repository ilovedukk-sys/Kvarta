using System;
using Windows.UI.ViewManagement;

namespace Kvarta.Common
{
    /// <summary>The system progress dots in the status bar. Shown while at least one operation runs.</summary>
    public static class Busy
    {
        private static int _count;

        public static IDisposable Show()
        {
            _count++;
            Update();
            return new Scope();
        }

        private static async void Update()
        {
            var indicator = StatusBar.GetForCurrentView().ProgressIndicator;
            indicator.Text = " ";
            indicator.ProgressValue = null;
            if (_count > 0) await indicator.ShowAsync();
            else await indicator.HideAsync();
        }

        private sealed class Scope : IDisposable
        {
            private bool _done;

            public void Dispose()
            {
                if (_done) return;
                _done = true;
                _count--;
                Update();
            }
        }
    }
}
