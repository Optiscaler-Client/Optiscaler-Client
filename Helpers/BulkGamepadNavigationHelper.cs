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

public class BulkGamepadNavigationHelper : ScrollableGamepadHelperBase
{
    private IInputElement? _lastSidebarFocus;

    public BulkGamepadNavigationHelper(Window window, ScrollViewer? scrollViewer) : base(window, scrollViewer)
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

            var focused = TopLevel.GetTopLevel(_window)?.FocusManager?.GetFocusedElement() as Avalonia.Controls.Control;

            switch (e.Button)
            {
                case GamepadButton.DPadDown:
                case GamepadButton.ThumbLeftDown:
                    var openComboDown = GetOpenComboBox();
                    if (openComboDown != null)
                    {
                        if (openComboDown.SelectedIndex < openComboDown.ItemCount - 1)
                            openComboDown.SelectedIndex++;
                        break;
                    }

                    if (IsInGamesList(focused))
                    {
                        if (!IsControlVisibleInScrollViewer(focused))
                        {
                            FocusFirstGame();
                            break;
                        }

                        // Prevent wrapping at the end of the list
                        var gamesList = _window.FindControl<ItemsControl>("GamesList");
                        if (gamesList != null)
                        {
                            var lastItem = gamesList.GetVisualDescendants().OfType<Border>().LastOrDefault(b => b.Classes.Contains("InteractiveOption"));
                            if (focused == lastItem)
                                return;
                        }
                    }

                    if (focused?.Name == "BtnOptiStable" || focused?.Name == "BtnOptiBeta" || focused?.Name == "BtnOptiCustom")
                    {
                        var cmb = _window.FindControl<ComboBox>("CmbOptiVersion");
                        cmb?.Focus(NavigationMethod.Directional);
                    }
                    else
                    {
                        SimulateKey(Key.Tab);
                    }
                    break;

                case GamepadButton.DPadUp:
                case GamepadButton.ThumbLeftUp:
                    var openComboUp = GetOpenComboBox();
                    if (openComboUp != null)
                    {
                        if (openComboUp.SelectedIndex > 0)
                            openComboUp.SelectedIndex--;
                        break;
                    }

                    if (IsInGamesList(focused) && !IsControlVisibleInScrollViewer(focused))
                    {
                        FocusFirstGame(reverse: true);
                        break;
                    }
                    if (focused?.Name == "CmbOptiVersion")
                    {
                        var btn = _window.FindControl<Button>("BtnOptiStable");
                        btn?.Focus(NavigationMethod.Directional);
                    }
                    else
                    {
                        SimulateKey(Key.Tab, KeyModifiers.Shift);
                    }
                    break;

                case GamepadButton.DPadLeft:
                case GamepadButton.ThumbLeftLeft:
                    if (IsInGamesList(focused))
                    {
                        // Return to sidebar remembering last focus
                        if (_lastSidebarFocus != null)
                        {
                            _lastSidebarFocus.Focus(NavigationMethod.Directional);
                        }
                        else
                        {
                            _window.FindControl<Control>("TxtSearch")?.Focus(NavigationMethod.Directional);
                        }
                    }
                    else if (focused?.Name == "TxtSearch")
                    {
                        _window.FindControl<Control>("BorderSelectAll")?.Focus(NavigationMethod.Directional);
                    }
                    else if (focused?.Name == "BtnOptiBeta")
                    {
                        _window.FindControl<Control>("BtnOptiStable")?.Focus(NavigationMethod.Directional);
                    }
                    else if (focused?.Name == "BtnOptiCustom")
                    {
                        var btnBeta = _window.FindControl<Control>("BtnOptiBeta");
                        if (btnBeta != null && btnBeta.IsVisible)
                            btnBeta.Focus(NavigationMethod.Directional);
                        else
                            _window.FindControl<Control>("BtnOptiStable")?.Focus(NavigationMethod.Directional);
                    }
                    else
                    {
                        SimulateKey(Key.Tab, KeyModifiers.Shift);
                    }
                    break;

                case GamepadButton.DPadRight:
                case GamepadButton.ThumbLeftRight:
                    if (!IsInGamesList(focused))
                    {
                        if (focused?.Name == "BorderSelectAll" || focused?.Name == "ChkSelectAll")
                        {
                            _window.FindControl<Control>("TxtSearch")?.Focus(NavigationMethod.Directional);
                        }
                        else if (focused?.Name == "BtnOptiStable")
                        {
                            var btnBeta = _window.FindControl<Control>("BtnOptiBeta");
                            if (btnBeta != null && btnBeta.IsVisible)
                                btnBeta.Focus(NavigationMethod.Directional);
                            else
                            {
                                var btnCustom = _window.FindControl<Control>("BtnOptiCustom");
                                if (btnCustom != null && btnCustom.IsVisible)
                                    btnCustom.Focus(NavigationMethod.Directional);
                                else
                                {
                                    _lastSidebarFocus = focused;
                                    FocusFirstGame(fallbackToFirst: true);
                                }
                            }
                        }
                        else if (focused?.Name == "BtnOptiBeta")
                        {
                            var btnCustom = _window.FindControl<Control>("BtnOptiCustom");
                            if (btnCustom != null && btnCustom.IsVisible)
                                btnCustom.Focus(NavigationMethod.Directional);
                            else
                            {
                                _lastSidebarFocus = focused;
                                FocusFirstGame(fallbackToFirst: true);
                            }
                        }
                        else
                        {
                            _lastSidebarFocus = focused;
                            FocusFirstGame(fallbackToFirst: true);
                        }
                    }
                    else
                    {
                        SimulateKey(Key.Tab);
                    }
                    break;

                case GamepadButton.A:
                    var openComboA = GetOpenComboBox();
                    if (openComboA != null)
                    {
                        openComboA.IsDropDownOpen = false;
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => openComboA.Focus(Avalonia.Input.NavigationMethod.Directional), Avalonia.Threading.DispatcherPriority.Background);
                        break;
                    }
                    ActivateFocusedElement(raiseClickOnCheckBox: true);
                    break;

                case GamepadButton.B:
                    // If dropdown open, B should close it.
                    var openComboB = GetOpenComboBox();
                    if (openComboB != null)
                    {
                        openComboB.IsDropDownOpen = false;
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => openComboB.Focus(Avalonia.Input.NavigationMethod.Directional), Avalonia.Threading.DispatcherPriority.Background);
                        return;
                    }
                    _window.Close(null);
                    break;
            }
        });
    }

    private ComboBox? GetOpenComboBox()
    {
        return _window.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault(c => c.IsDropDownOpen);
    }

    private bool IsInGamesList(Avalonia.Controls.Control? control)
    {
        if (control == null) return false;
        var scrollView = _window.FindControl<ScrollViewer>("GamesScrollViewer");
        if (scrollView == null) return false;

        var ancestors = control.GetVisualAncestors();
        return ancestors.Contains(scrollView);
    }

    private bool IsControlVisibleInScrollViewer(Avalonia.Controls.Control? control) =>
        IsControlVisibleInScrollViewer(control, _scrollViewer);

    private void FocusFirstGame(bool reverse = false, bool fallbackToFirst = false)
    {
        var gamesList = _window.FindControl<ItemsControl>("GamesList");
        if (gamesList != null)
        {
            var items = gamesList.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("InteractiveOption")).ToList();
            if (reverse) items.Reverse();

            // Prefer second visible item to avoid snapping back if user scrolled
            Border? firstVisibleItem = null;
            double firstVisibleY = -1;

            foreach (var item in items)
            {
                if (IsControlVisibleInScrollViewer(item))
                {
                    if (firstVisibleItem == null)
                    {
                        firstVisibleItem = item;
                        firstVisibleY = item.Bounds.Top;
                    }
                    else
                    {
                        if (Math.Abs(item.Bounds.Top - firstVisibleY) >= 5.0)
                        {
                            item.Focus(NavigationMethod.Directional);
                            return;
                        }
                    }
                }
            }

            if (firstVisibleItem != null)
            {
                firstVisibleItem.Focus(NavigationMethod.Directional);
                return;
            }

            if (fallbackToFirst)
            {
                var firstItem = items.FirstOrDefault();
                if (firstItem != null)
                {
                    firstItem.Focus(NavigationMethod.Directional);
                    return;
                }
            }
        }
        SimulateKey(Key.Tab);
    }
}
