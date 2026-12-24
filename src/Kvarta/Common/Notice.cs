using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;

namespace Kvarta.Common
{
    /// <summary>A short message in an accent stripe at the top, like the system ones.</summary>
    public static class Notice
    {
        private const double Height = 72;
        private static Popup _popup;
        private static TextBlock _text;
        private static TranslateTransform _shift;
        private static DispatcherTimer _timer;

        public static void Show(string message)
        {
            if (_popup == null) Create();
            _text.Text = message;
            ((FrameworkElement)_popup.Child).Width = Window.Current.Bounds.Width;
            _timer.Stop();
            if (!_popup.IsOpen)
            {
                _popup.IsOpen = true;
                Slide(-Height - 40, 0, null);
            }
            _timer.Start();
        }

        private static void Create()
        {
            var resources = Application.Current.Resources;
            _shift = new TranslateTransform();
            _text = new TextBlock { Style = (Style)resources["NoticeTextStyle"] };
            var stripe = new Border
            {
                MinHeight = Height,
                Background = (Brush)resources["PhoneAccentBrush"],
                RenderTransform = _shift,
                Child = _text
            };
            stripe.Tapped += (s, e) => Hide();
            _popup = new Popup { Child = stripe };
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _timer.Tick += (s, e) => Hide();
        }

        private static void Hide()
        {
            _timer.Stop();
            Slide(0, -Height - 40, () => _popup.IsOpen = _timer.IsEnabled);
        }

        private static void Slide(double from, double to, Action done)
        {
            var move = new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = TimeSpan.FromMilliseconds(250),
                EasingFunction = new ExponentialEase
                {
                    Exponent = 5,
                    EasingMode = done == null ? EasingMode.EaseOut : EasingMode.EaseIn
                }
            };
            Storyboard.SetTarget(move, _shift);
            Storyboard.SetTargetProperty(move, "Y");
            var story = new Storyboard();
            story.Children.Add(move);
            if (done != null) story.Completed += (s, e) => done();
            story.Begin();
        }
    }
}
