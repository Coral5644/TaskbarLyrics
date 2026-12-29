using Xunit;

namespace TaskbarLyrics.App.Tests;

public class WeatherSlotLayoutTests
{
    [Fact]
    public void ControlPanelExitWorksWithoutSendingAnyPlayerCommands()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                int exits = 0, controls = 0, toggles = 0;
                using var panel = new LyricsControlPanelWindow(_ => controls++, _ => controls++);
                panel.ExitRequested = () => exits++;
                panel.ToggleTranslationRequested = () => toggles++;
                var button = panel.ExitLyricsButton;
                Assert.Equal(System.Windows.Visibility.Visible, panel.PlayerExtensions.Visibility);
                Assert.Equal(System.Windows.Visibility.Visible, button.Visibility);
                Assert.Contains("TaskbarLyrics", button.ToolTip.ToString(), StringComparison.Ordinal);
                Assert.Equal(456, panel.Width);
                Assert.Equal(124, panel.Height);
                Assert.Equal(88, panel.PlayerExtensions.Width);
                Assert.Equal(48, panel.PlayerExtensions.Height);
                panel.UpdateTrack(null, false, null, null, false, default);
                var translation = panel.TranslationButton;
                Assert.Null(translation.Tag);
                Assert.Equal(Text.T("UI_EnableLyricTranslation"), translation.ToolTip);
                translation.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert.Equal(1, toggles);
                Assert.Equal(0, exits);
                panel.UpdateTrack(null, false, null, null, true, default);
                Assert.Equal("accent", translation.Tag);
                Assert.Equal(Text.T("UI_DisableLyricTranslation"), translation.ToolTip);
                translation.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert.Equal(2, toggles);
                panel.UpdateTrack(null, false, null, null, false, default);
                Assert.Null(translation.Tag);
                button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert.Equal(1, exits);
                Assert.Equal(0, controls);
            }
            catch (Exception error) { failure = error; }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(12)));
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Theory]
    [InlineData("Netease")]
    [InlineData("QQMusic")]
    public void PausedSongsStayVisibleUntilExit(string source)
    {
        var track = new TaskbarLyrics.Core.Models.TrackInfo("1", "Test", "Artist", "", source, TimeSpan.FromMinutes(4));
        var paused = new TaskbarLyrics.Core.Models.PlaybackSnapshot(false, TimeSpan.FromSeconds(15), track);
        var visibility = new LyricsContentVisibilityStateMachine();
        var now = DateTimeOffset.UtcNow;
        visibility.ApplySettings(false, now);
        var kind = PlaybackInputPolicy.Classify(paused);
        Assert.Equal(PlaybackInputKind.ValidTrack, kind);
        Assert.True(visibility.ObservePlaybackInput(kind, now).IsVisible);
        Assert.True(visibility.ObservePlaybackInput(kind, now.AddHours(1)).IsVisible);
        Assert.True(visibility.ObservePlaybackInput(PlaybackInputKind.NoPlayback, now.AddHours(2)).IsVisible);
    }

    [Theory]
    [InlineData(158, 158)]
    [InlineData(160, 158)]
    [InlineData(240, 234)]
    [InlineData(510, 300)]
    public void GrowsOnlyInsideTheGap(double firstIcon, double expectedWidth)
    {
        var bounds = new[] { new TaskbarInterval(8, 158) { IsWidgets = true },
            new TaskbarInterval(firstIcon, firstIcon + 40), new TaskbarInterval(1420, 1706) };
        Assert.True(WeatherSlotLayout.TryPlace(1706, 300, bounds, out var slot));
        Assert.Equal(0, slot.Start);
        Assert.Equal(expectedWidth, slot.Length);
        Assert.True(slot.IsWidgets);
    }

    [Fact]
    public void CannotCoverOtherButtonsOrUnknownBounds()
    {
        Assert.False(WeatherSlotLayout.TryPlace(1500, 300, null, out _));
        Assert.False(WeatherSlotLayout.TryPlace(1500, 300, [], out _));
        Assert.False(WeatherSlotLayout.TryPlace(1500, 300, [new(0, 48)], out _));
        Assert.False(WeatherSlotLayout.TryPlace(1500, 300,
            [new(8, 158) { IsWidgets = true }, new(120, 164)], out _));
        Assert.False(WeatherSlotLayout.IsWidgetButton("StartButton", "Taskbar.ExperienceToggleButton"));
        Assert.True(WeatherSlotLayout.IsWidgetButton("WidgetsButton", null));
    }

    [Fact]
    public void PreservesWidgetIdentityAt150Percent()
    {
        var actual = TaskbarOccupiedSpaceProvider.ToLogicalBounds(
            [new(-2548, -2323) { IsWidgets = true }], -2560, 1.5);
        Assert.Equal(new TaskbarInterval(8, 158) { IsWidgets = true }, Assert.Single(actual));
    }

    [Fact]
    public void FractionalGapDoesNotThrow()
    {
        Assert.True(TaskbarFreeSpaceLayout.TryPlace(1400, 420, 0,
            [new(0, 158.4), new(532, 1400)], out var slot));
        Assert.Equal(166.4, slot.Start, 3);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.50)]
    [InlineData(2)]
    public void GlassKeepsNativeEdgesAndFollowsLiveColors(double scale)
    {
        var w = (int)Math.Ceiling(158 * scale);
        var h = (int)Math.Ceiling(48 * scale);
        var bands = new byte[8 * w];
        Array.Fill(bands, (byte)20, 0, w * 4);
        Array.Fill(bands, (byte)80, w * 4, w * 4);
        var pixels = WeatherGlass.Interpolate(bands, w, h, scale);
        int Index(int x, int y) => (y * w + x) * 4;
        for (int x = 0; x < w; x++)
        {
            Assert.Equal(0, pixels[Index(x, 0) + 3]);
            Assert.Equal(0, pixels[Index(x, h - 1) + 3]);
            Assert.Equal(0, pixels[Index(x, (int)Math.Round(2 * scale)) + 3]);
        }
        Assert.Equal(0, pixels[Index(w - 1, h / 2) + 3]);
        Assert.Equal(255, pixels[Index(w / 2, h / 2) + 3]);
        Assert.InRange((int)pixels[Index(w / 2, h / 2)], 48, 53);
        Assert.True(pixels[Index(w / 2, h / 3)] < pixels[Index(w / 2, h * 2 / 3)]);
    }
}
