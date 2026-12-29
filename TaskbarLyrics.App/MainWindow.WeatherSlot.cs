using System.Windows;
using System.Windows.Media;
using TaskbarLyrics.Core.Utilities;

namespace TaskbarLyrics.App;

public partial class MainWindow
{
    private readonly WeatherGlass _weatherGlass = new();
    private bool _weatherMode;
    private bool _slotReady;
    private bool _regionWantsSurface = true;
    private bool _regionWantsInput = true;
    private bool? _lastSlotShown;

    internal void SetWeatherSlot(bool active, bool ready, System.Drawing.Rectangle area = default,
        double scale = 1, IntPtr taskbar = default)
    {
        _weatherGlass.Configure(area, scale, taskbar);
        if (active && ready && _regionWantsSurface) _weatherGlass.Refresh(this);
        if (_weatherMode == active && _slotReady == ready) return;
        _weatherMode = active;
        _slotReady = ready;
        RefreshWeatherSurface();
    }

    private void RefreshWeatherSurface()
    {
        var show = _regionWantsSurface && (!_weatherMode || _slotReady);
        if (_weatherMode)
        {
            // Only the underlying widget needs masking. All remaining pixels
            // expose the taskbar's actual composition including its top border.
            RootBorder.Background = Brushes.Transparent;
            if (show) _weatherGlass.Refresh(this);
            else _weatherGlass.Clear(this);
            if (_lastSlotShown != show)
            {
                _lastSlotShown = show;
                if (!show) CloseControlPanel();
                Log.Diagnostic("WEATHER_SLOT",
                    $"Lyrics={show} BoundsReady={_slotReady}");
            }
        }
        else if (_lastSlotShown.HasValue)
        {
            _lastSlotShown = null;
            _weatherGlass.Clear(this);
            if (!_currentSettings.UseFloatingWindow) RootBorder.Background = Brushes.Transparent;
            RootBorder.CornerRadius = new CornerRadius(8);
        }
        RootBorder.IsHitTestVisible = show && _regionWantsInput;
        RootBorder.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }
}
