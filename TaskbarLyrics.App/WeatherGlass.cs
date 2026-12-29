using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TaskbarLyrics.Core.Utilities;
using Drawing = System.Drawing;

namespace TaskbarLyrics.App;

// Only reconstruct the pixels behind the weather glyphs. The top border, lower
// edge and all pixels past Widgets stay transparent. No desktop images are saved.
internal sealed class WeatherGlass
{
    private Drawing.Rectangle _bounds;
    private double _scale;
    private IntPtr _taskbar;
    private long _last;
    private int _generation;
    private bool _busy;
    private byte[]? _previous;

    public void Configure(Drawing.Rectangle bounds, double scale, IntPtr taskbar)
    {
        if (_bounds == bounds && _scale == scale && _taskbar == taskbar) return;
        _bounds = bounds;
        _scale = scale;
        _taskbar = taskbar;
        _previous = null;
        _last = 0;
        ++_generation;
    }

    public void Clear(Window window)
    {
        ++_generation;
        _previous = null;
        _last = 0;
        window.Background = Brushes.Transparent;
    }

    public void Refresh(Window window)
    {
        if (_bounds.Width is < 12 or > 1500 || _bounds.Height is < 20 or > 400 || _taskbar == IntPtr.Zero)
        {
            Clear(window);
            return;
        }
        long now = Environment.TickCount64;
        if (_busy || (_last != 0 && now - _last < 350)) return;
        _last = now;
        _busy = true;
        TaskObserver.Observe(UpdateAsync(window, _bounds, _scale, _taskbar, _generation), "weather glass");
    }

    private async Task UpdateAsync(Window window, Drawing.Rectangle area, double scale, IntPtr taskbar, int token)
    {
        try
        {
            var bands = await Task.Run(() => ReadEdges(area, scale, taskbar));
            if (token != _generation || bands is null || !window.IsVisible) return;
            if (_previous is not null && _previous.AsSpan().SequenceEqual(bands)) return;
            _previous = bands;
            var pixels = Interpolate(bands, area.Width, area.Height, scale);
            var image = BitmapSource.Create(area.Width, area.Height, 96 * scale, 96 * scale,
                PixelFormats.Bgra32, null, pixels, area.Width * 4);
            image.Freeze();
            var patch = new ImageBrush(image)
            {
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, area.Width / scale, area.Height / scale),
                TileMode = TileMode.None
            };
            patch.Freeze();
            window.Background = patch;
        }
        finally { _busy = false; }
    }

    // Two single-pixel rows inside the taskbar, outside the weather and lyric ink.
    private static byte[]? ReadEdges(Drawing.Rectangle area, double scale, IntPtr taskbar)
    {
        int inset = Math.Max(2, (int)Math.Round(2 * scale));
        int y0 = area.Top + inset, y1 = area.Bottom - 1 - inset;
        foreach (int x in new[] { area.Left + 2, area.Left + area.Width / 2, area.Right - 2 })
            if (GetAncestor(WindowFromPoint(new(x, y0)), 2) != taskbar ||
                GetAncestor(WindowFromPoint(new(x, y1)), 2) != taskbar) return null;
        try
        {
            using var edges = new Drawing.Bitmap(area.Width, 2, Drawing.Imaging.PixelFormat.Format32bppRgb);
            using (var graphics = Drawing.Graphics.FromImage(edges))
            {
                var row = new Drawing.Size(area.Width, 1);
                graphics.CopyFromScreen(area.Left, y0, 0, 0, row);
                graphics.CopyFromScreen(area.Left, y1, 0, 1, row);
            }
            var data = edges.LockBits(new Drawing.Rectangle(0, 0, area.Width, 2),
                Drawing.Imaging.ImageLockMode.ReadOnly, Drawing.Imaging.PixelFormat.Format32bppRgb);
            try
            {
                var bytes = new byte[area.Width * 8];
                Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
                return bytes;
            }
            finally { edges.UnlockBits(data); }
        }
        catch (Exception e) when (e is ExternalException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    internal static byte[] Interpolate(byte[] bands, int width, int height, double scale)
    {
        var pixels = new byte[width * height * 4];
        var radius = Math.Max(2, (int)Math.Round(3 * scale));
        var inset = Math.Max(2, (int)Math.Round(2 * scale));
        for (int x = 0; x < width; x++)
        {
            int left = Math.Max(0, x - radius), right = Math.Min(width - 1, x + radius);
            var edgeX = Math.Clamp(Math.Min(x, width - 1 - x) / (6 * scale), 0, 1);
            for (int c = 0; c < 3; c++)
            {
                int upper = 0, lower = 0;
                for (int i = left; i <= right; i++)
                {
                    upper += bands[i * 4 + c];
                    lower += bands[(width + i) * 4 + c];
                }
                for (int y = inset + 1; y < height - 1 - inset; y++)
                {
                    int index = (y * width + x) * 4;
                    double t = (y - inset) / (double)(height - 1 - 2 * inset);
                    // Stable sub-pixel noise hides color banding in acrylic.
                    double grain = ((x * 73 + y * 179 + x * y * 31) & 255) / 255.0 - 0.5;
                    pixels[index + c] = (byte)Math.Clamp(Math.Round(
                        (upper + t * (lower - upper)) / (right - left + 1) + grain * 2), 0, 255);
                    if (c == 0)
                    {
                        double edgeY = Math.Clamp((Math.Min(y, height - 1 - y) - inset) / (3 * scale), 0, 1);
                        pixels[index + 3] = (byte)Math.Round(edgeX * edgeY * 255);
                    }
                }
            }
        }
        return pixels;
    }

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Drawing.Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
}
