using System;
using System.Threading;
using System.Threading.Tasks;
using Kvarta.Core.Api;
using Kvarta.Core.Auth;
using Kvarta.Pages;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Kvarta.Common
{
    /// <summary>Common behaviour of all pages: loading, errors, going to albums and artists.</summary>
    public class PageBase : Page
    {
        private CancellationTokenSource _visit = new CancellationTokenSource();

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            _visit = new CancellationTokenSource();
            base.OnNavigatedTo(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _visit.Cancel();
            base.OnNavigatedFrom(e);
        }

        /// <summary>Returns true when the page itself has used the Back button.</summary>
        public virtual bool HandleBack()
        {
            return false;
        }

        /// <summary>Runs an operation that ends when the user leaves the page.</summary>
        protected async void Run(Func<CancellationToken, Task> operation)
        {
            var token = _visit.Token;
            try
            {
                using (Busy.Show()) await operation(token);
            }
            catch (OperationCanceledException)
            {
                // The user has left the page.
            }
            catch (SignedOutException)
            {
                // App shows the sign-in page.
            }
            catch (Exception error)
            {
                if (!token.IsCancellationRequested) Notice.Show(Texts.Explain(error));
            }
        }

        /// <summary>Sends a player command. If there is nowhere to play, asks for a device and repeats it there.</summary>
        protected void Command(Func<Task> command)
        {
            Run(async token =>
            {
                try
                {
                    await command();
                }
                catch (ApiException error) when (error.Error == ApiError.NoActiveDevice)
                {
                    DevicesPage.Pending = command;
                    if (!token.IsCancellationRequested) Frame.Navigate(typeof(DevicesPage));
                }
            });
        }

        protected void Open(CoverItem item)
        {
            Previews.Remember(item);
            Open(item.Uri);
        }

        protected void Open(string uri)
        {
            var target = App.PageFor(uri);
            if (target != null) Frame.Navigate(target, uri);
        }

        protected static void ReportFailure(object sender, LoadFailure failure)
        {
            if (!(failure.Error is SignedOutException)) Notice.Show(Texts.Explain(failure.Error));
        }
    }
}
