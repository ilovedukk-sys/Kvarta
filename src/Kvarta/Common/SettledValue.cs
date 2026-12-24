using System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;

namespace Kvarta.Common
{
    /// <summary>
    /// Lets a slider show a changing value and still be dragged: reports the value only after the finger stops.
    /// </summary>
    public sealed class SettledValue
    {
        private readonly Slider _slider;
        private readonly Action<int> _changed;
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        private bool _showing;

        public SettledValue(Slider slider, Action<int> changed)
        {
            _slider = slider;
            _changed = changed;
            _slider.ValueChanged += OnValueChanged;
            _timer.Tick += OnSettled;
        }

        /// <summary>True while the user is choosing.</summary>
        public bool IsBusy
        {
            get { return _timer.IsEnabled; }
        }

        public void Show(double value, double maximum)
        {
            if (IsBusy) return;
            _showing = true;
            _slider.Maximum = Math.Max(1, maximum);
            _slider.Value = value;
            _showing = false;
        }

        private void OnValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (_showing) return;
            _timer.Stop();
            _timer.Start();
        }

        private void OnSettled(object sender, object e)
        {
            _timer.Stop();
            _changed((int)_slider.Value);
        }
    }
}
