using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;
using TaskbarLyrics.Core.Utilities;

namespace TaskbarLyrics.App;

public partial class LyricsControlPanelWindow
{
    private DateTimeOffset _suppressSyntheticFocusUntil;
    private MediaHotkeyBinding? _suppressedSyntheticBinding;

    internal Action<string>? OpenPlayerSettings { private get; set; }
    internal Action? ExitRequested { private get; set; }
    internal Action? ToggleTranslationRequested { private get; set; }
    private bool? _displayedTranslation;

    private void OnToggleTranslation(object sender, RoutedEventArgs e)
    {
        if (_disposed || IsOpening || IsClosing || ToggleTranslationRequested is not { } toggle) return;
        e.Handled = true;
        toggle();
    }

    private void PaintTranslation(bool enabled)
    {
        if (_displayedTranslation == enabled) return;
        _displayedTranslation = enabled;
        TranslationButton.Tag = enabled ? "accent" : null;
        var action = Text.T(enabled ? "UI_DisableLyricTranslation" : "UI_EnableLyricTranslation");
        TranslationButton.ToolTip = action;
        AutomationProperties.SetName(TranslationButton, action);
    }

    private void OnDismissPanel(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (CanInteract) HidePanel();
    }

    private void OnExitLyrics(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (!CanInteract || ExitRequested is not { } exit) return;
        ExitRequested = null;
        // WPF may still be animating the popup after IsOpen becomes false.
        // Keep the lyrics dispatcher alive until the popup has detached.
        var menu = DismissPanelButton.ContextMenu;
        var waitForPopup = menu.IsLoaded;
        if (waitForPopup) menu.Unloaded += AfterMenuUnloaded;
        HidePanel(immediate: true);
        if (!waitForPopup) exit();

        void AfterMenuUnloaded(object sender, RoutedEventArgs args)
        {
            menu.Unloaded -= AfterMenuUnloaded;
            exit();
        }
    }

    private void OnOpenPlayerSettings(object sender, RoutedEventArgs e)
    {
        if (!CanInteract || !_extensions.State.IsVisible || _extensions.State.SettingsSourceId is not { } id ||
            OpenPlayerSettings is not { } open) return;
        HidePanel(immediate: true);
        open(id);
    }

    internal void UpdatePlayerExtensions(PlayerExtensionContext? context) => _extensions.Update(context);

    private void PaintPlayerExtensions()
    {
        var state = _extensions.State;
        PlayerExtensionPanelRenderer.ApplyVisibility(state, OpenPlayerButton, PlaybackOrderButton, FavoriteStatus);
        // Keep translation and panel dismissal available even without a player.
        OpenPlayerSettingsButton.Visibility = state.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        var count = PlayerActionGrid.Children.OfType<System.Windows.Controls.Button>()
            .Count(button => button.Visibility == Visibility.Visible);
        var rows = (count + 1) / 2;
        PlayerActionGrid.FirstColumn = count % 2;
        if (PlayerActionGrid.Rows != rows)
        {
            PlayerActionGrid.Rows = rows;
            PlayerExtensions.Height = rows * 38 + PlayerExtensions.Padding.Top + PlayerExtensions.Padding.Bottom;
            if (CanInteract) UpdateOpenPlacement();
        }

        PaintOpenApp();
        PaintPlaybackOrder();
        PaintFavorite();
    }

    private void PaintOpenApp() =>
        PlayerExtensionPanelRenderer.PaintOpenApp(_extensions.State, OpenPlayerButton, OpenPlayerIcon);

    private void PaintPlaybackOrder() =>
        PlayerExtensionPanelRenderer.PaintPlaybackOrder(_extensions.State, PlaybackOrderButton, PlaybackOrderIcon);

    private void PaintFavorite() =>
        PlayerExtensionPanelRenderer.PaintFavorite(_extensions.State, this, FavoriteStatus, FavoriteHeart);

    private void OnOpenPlayer(object sender, RoutedEventArgs e)
    {
        if (!CanInteract || !OpenPlayerButton.IsEnabled) return;
        AutomationProperties.SetName(OpenPlayerButton, Text.T("UI_OpenApp"));
        TaskObserver.Observe(OpenPlayerAsync(), "open player");
    }

    private async Task OpenPlayerAsync()
    {
        var opened = await _extensions.OpenAppAsync();
        if (!CanInteract) return;
        if (opened == true) HidePanel();
        else if (opened == false) AutomationProperties.SetName(OpenPlayerButton, Text.T("UI_OpenPlayerUnavailable"));
    }

    private void OnPlaybackOrderClick(object sender, RoutedEventArgs e)
    {
        if (CanInteract && PlaybackOrderButton.IsEnabled)
            TaskObserver.Observe(_extensions.CycleOrderAsync(), "playback mode command");
    }

    private void OnFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (!CanInteract || !FavoriteStatus.IsEnabled) return;
        var pointer = !ShowKeyboardFocus;
        TaskObserver.Observe(_extensions.ToggleFavoriteAsync(async (binding, cancellationToken) =>
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            cancellationToken.ThrowIfCancellationRequested();
            if (pointer && binding is { } shortcut)
            {
                _suppressedSyntheticBinding = shortcut;
                _suppressSyntheticFocusUntil = _timeProvider.GetUtcNow().AddMilliseconds(250);
            }
        }), "favorite command");
    }

    private bool IsSuppressedSyntheticFavoriteKey(Key key)
    {
        if (ShowKeyboardFocus || _suppressedSyntheticBinding is not { } binding) return false;
        if (_timeProvider.GetUtcNow() > _suppressSyntheticFocusUntil)
        {
            _suppressedSyntheticBinding = null;
            return false;
        }
        var virtualKey = KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey == binding.VirtualKey) return true;
        return key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.System;
    }
}
