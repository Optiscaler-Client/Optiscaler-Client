using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OptiscalerClient.Models;
using OptiscalerClient.Services;

namespace OptiscalerClient.Helpers;

public class GamepadDialogNavigationHelper : ScrollableGamepadHelperBase
{
    public Func<GamepadButton, bool>? CustomNavigationHandler { get; set; }

    public GamepadDialogNavigationHelper(Window window, ScrollViewer? scrollViewer) : base(window, scrollViewer)
    {
        StartGamepadListening(OnGamepadInput);
    }

    private void OnGamepadInput(object? sender, GamepadEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (IsInputSuspended) return;

            if (HandleRightStickVerticalInput(e))
                return;

            if (!e.IsPressed) return;
            if (!_window.IsVisible) return;
            if (HasOpenOwnedWindow()) return;

            MarkGamepadModeActive();

            // While a ComboBox popup is open, D-Pad/left-stick up/down should
            // step through its items instead of Tab-ing away, and A/B should
            // close it and restore focus to the ComboBox itself. Mirrors the
            // fix already applied to GamepadNavigationHelper's Settings tab
            // (see gamepad_implementation_log.md, section 15).
            var openCombo = _window.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault(x => x.IsDropDownOpen);
            if (openCombo != null)
            {
                switch (e.Button)
                {
                    case GamepadButton.DPadDown:
                    case GamepadButton.ThumbLeftDown:
                        if (openCombo.SelectedIndex < openCombo.ItemCount - 1)
                            openCombo.SelectedIndex++;
                        return;

                    case GamepadButton.DPadUp:
                    case GamepadButton.ThumbLeftUp:
                        if (openCombo.SelectedIndex > 0)
                            openCombo.SelectedIndex--;
                        return;

                    case GamepadButton.A:
                    case GamepadButton.B:
                        openCombo.IsDropDownOpen = false;
                        Dispatcher.UIThread.Post(() => openCombo.Focus(NavigationMethod.Directional), DispatcherPriority.Background);
                        return;
                }
                return;
            }

            bool handled = CustomNavigationHandler?.Invoke(e.Button) ?? false;
            if (handled) return;

            switch (e.Button)
            {
                case GamepadButton.DPadDown:
                case GamepadButton.ThumbLeftDown:
                case GamepadButton.DPadRight:
                case GamepadButton.ThumbLeftRight:
                    SimulateKey(Key.Tab);
                    break;

                case GamepadButton.DPadUp:
                case GamepadButton.ThumbLeftUp:
                case GamepadButton.DPadLeft:
                case GamepadButton.ThumbLeftLeft:
                    SimulateKey(Key.Tab, KeyModifiers.Shift);
                    break;

                case GamepadButton.A:
                    ActivateFocusedElement(raiseClickOnCheckBox: false);
                    break;

                case GamepadButton.B:
                    _window.Close(null);
                    break;
            }
        });
    }

}
