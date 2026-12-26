// Phase 3 presentation split: ManageGameWindow member group.
using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OptiscalerClient.Models;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Avalonia.Controls.Shapes;

using Avalonia.Layout;
using OptiscalerClient.Services;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using System.Collections.Generic;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Presentation;
using Avalonia.Input;
using Avalonia.VisualTree;


namespace OptiscalerClient.Views
{
    public partial class ManageGameWindow
    {
        private void InitializeGamepadNavigation()
        {
            if (_gamepadService == null) return;

            _gamepadService.GamepadInputReceived += OnGamepadInputReceived;
            _gamepadService.GamepadConnectionChanged += OnGamepadConnectionChanged;
            _gamepadService.StartListening();
        }

        private void ManageGameWindow_Closed(object? sender, EventArgs e)
        {
            _isClosed = true;
            StopWaitingForCompatibilityRefresh();
            this.RemoveHandler(InputElement.PointerMovedEvent, ManageGameWindow_PointerMoved);
            StopWikiFetchingAnimation();

            if (_gamepadService == null) return;

            _gamepadService.GamepadInputReceived -= OnGamepadInputReceived;
            _gamepadService.GamepadConnectionChanged -= OnGamepadConnectionChanged;
            _gamepadService.StopListening();
            _gamepadService = null;
        }

        private void OnGamepadConnectionChanged(object? sender, bool isConnected)
        {
            if (!isConnected) return;

            // Avoid processing the same held button that opened this dialog.
            _ignoreGamepadInputUntilUtc = DateTime.UtcNow.AddMilliseconds(200);
        }

        private void OnGamepadInputReceived(object? sender, GamepadEventArgs e)
        {
            // Intercepted before the IsPressed-only filter below: right-stick scroll needs both
            // press AND release to track the "held" state and stop scrolling when released.
            if (e.Button == GamepadButton.ThumbRightUp || e.Button == GamepadButton.ThumbRightDown)
            {
                Dispatcher.UIThread.Post(() => HandleCompatSidebarRightStickInput(e));
                return;
            }

            if (!e.IsPressed) return;

            Dispatcher.UIThread.Post(() =>
            {
                if (!IsVisible) return;
                if (_gamepadInputSuspensionCount > 0) return;
                if (OwnedWindows.Count > 0) return;
                if (DateTime.UtcNow < _ignoreGamepadInputUntilUtc) return;

                SetControllerModeActive(true);

                if (HandleOpenComboBoxInput(e.Button))
                    return;

                EnsureGamepadFocus();

                switch (e.Button)
                {
                    case GamepadButton.DPadUp:
                    case GamepadButton.ThumbLeftUp:
                        MoveFocusInActiveSurface(NavigationDirection.Up);
                        break;

                    case GamepadButton.DPadDown:
                    case GamepadButton.ThumbLeftDown:
                        MoveFocusInActiveSurface(NavigationDirection.Down);
                        break;

                    case GamepadButton.DPadLeft:
                    case GamepadButton.ThumbLeftLeft:
                        MoveFocusInActiveSurface(NavigationDirection.Left);
                        break;

                    case GamepadButton.DPadRight:
                    case GamepadButton.ThumbLeftRight:
                        MoveFocusInActiveSurface(NavigationDirection.Right);
                        break;

                    case GamepadButton.A:
                        ActivateFocusedElement();
                        break;

                    case GamepadButton.B:
                    case GamepadButton.ThumbRightLeft:
                        HandleBackAction();
                        break;
                }
            });
        }

        private Point? _lastPointerPositionForModeDetection;

        private void ManageGameWindow_PointerMoved(object? sender, PointerEventArgs e)
        {
            var position = e.GetPosition(this);

            if (!_isControllerModeActive)
            {
                _lastPointerPositionForModeDetection = position;
                return;
            }

            // Avalonia raises synthetic PointerMoved events on layout changes or popups.
            // Only genuine mouse movement should switch to mouse mode.
            if (_lastPointerPositionForModeDetection is { } last)
            {
                var delta = position - last;
                if (Math.Abs(delta.X) < 1.0 && Math.Abs(delta.Y) < 1.0)
                {
                    _lastPointerPositionForModeDetection = position;
                    return;
                }
            }

            _lastPointerPositionForModeDetection = position;
            SetControllerModeActive(false);
            TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus();
        }

        private void SetControllerModeActive(bool active)
        {
            if (_isControllerModeActive == active) return;
            _isControllerModeActive = active;

            var txtX = this.FindControl<Control>("TxtCloseIconX");
            var badgeB = this.FindControl<Border>("BadgeCloseGamepadB");
            if (txtX != null) txtX.IsVisible = !active;
            if (badgeB != null) badgeB.IsVisible = active;
        }

        private void EnsureGamepadFocus()
        {
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            if (focused is Visual focusedVisual && IsInsideActiveSurface(focusedVisual))
                return;

            FocusFirstActiveElement();
        }

        private bool IsInsideActiveSurface(Visual focused)
        {
            var surface = GetActiveSurface();
            if (surface == null) return false;
            return focused == surface || focused.GetVisualAncestors().Contains(surface);
        }

        private Visual? GetActiveSurface()
        {
            var coverModal = this.FindControl<Grid>("BdCoverModal");
            if (coverModal?.IsVisible == true) return coverModal;

            var corruptModal = this.FindControl<Grid>("BdConfirmCorruptInstall");
            if (corruptModal?.IsVisible == true) return corruptModal;

            var cleanupModal = this.FindControl<Grid>("BdConfirmFolderCleanup");
            if (cleanupModal?.IsVisible == true) return cleanupModal;

            var uninstallModal = this.FindControl<Grid>("BdConfirmUninstall");
            if (uninstallModal?.IsVisible == true) return uninstallModal;

            return (Visual?)this.FindControl<Panel>("RootPanel") ?? this;
        }

        private enum NavigationDirection { Up, Down, Left, Right }

        private sealed class NavigationNode
        {
            public string Name { get; }
            public Control Control { get; }
            public int Row { get; }
            public int Col { get; }

            public NavigationNode(string name, Control control, int row, int col)
            {
                Name = name;
                Control = control;
                Row = row;
                Col = col;
            }
        }

        private bool MoveFocusInActiveSurface(NavigationDirection direction)
        {
            if (!IsAnyModalVisible())
                return MoveFocusInRootGrid(direction);

            return MoveFocusInVisualSurface(direction);
        }

        private bool MoveFocusInRootGrid(NavigationDirection direction)
        {
            var nodes = GetRootNavigationNodes();
            if (nodes.Count == 0) return false;

            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            var currentNode = ResolveFocusedNode(focused, nodes);
            if (currentNode == null)
            {
                var first = nodes.FirstOrDefault(n => n.Name == "BtnOptiStable")
                         ?? nodes.FirstOrDefault(n => n.Name == "CmbOptiVersion")
                         ?? nodes.OrderBy(n => n.Row).ThenBy(n => n.Col).First();
                FocusControl(first.Control);
                return true;
            }

            var target = FindGridDirectionTarget(currentNode, nodes, direction);
            if (target == null) return false;

            FocusControl(target.Control);
            return true;
        }

        private List<NavigationNode> GetRootNavigationNodes()
        {
            var nodes = new List<NavigationNode>();

            // Row 0: Tabs & Titlebar buttons
            AddRootNode(nodes, "BtnEditImage", 0, 0);
            AddRootNode(nodes, "BtnOptiStable", 0, 1);
            AddRootNode(nodes, "BtnOptiBeta", 0, 2);
            AddRootNode(nodes, "BtnOptiNightly", 0, 3);
            AddRootNode(nodes, "BtnOptiCustom", 0, 3);
            AddRootNode(nodes, "BtnExtrasInt8", 0, 4);
            AddRootNode(nodes, "BtnExtrasFp8", 0, 5);
            AddRootNode(nodes, "BtnClose", 0, 7);

            // Row 1: OptiScaler / FSR 4 Swap / Injection
            AddRootNode(nodes, "BtnEditTitle", 1, 0);
            AddRootNode(nodes, "CmbOptiVersion", 1, 2);
            AddRootNode(nodes, "CmbExtrasVersion", 1, 4);
            AddRootNode(nodes, "CmbInjectionMethod", 1, 6);
            AddRootNode(nodes, "CmbFakenvapiVersion", 1, 6);

            // Row 2: OptiPatcher / Output Upscaler / Upscaling Quality
            AddRootNode(nodes, "CmbOptiPatcherVersion", 2, 2);
            AddRootNode(nodes, "CmbOutputUpscaler", 2, 4);
            AddRootNode(nodes, "CmbUpscalingQuality", 2, 6);
            AddRootNode(nodes, "CmbNukemFGVersion", 2, 6);

            // Row 3: Frame Generation / Profile / Spoofing
            AddRootNode(nodes, "BtnFrameGeneration", 3, 2);
            AddRootNode(nodes, "CmbProfile", 3, 4);
            AddRootNode(nodes, "CmbSpoofing", 3, 6);

            // Row 4: Experimental zone
            AddRootNode(nodes, "CmbRenodxVersion", 4, 2);
            bool isSetupNrVisible = this.FindControl<Control>("PanelDlssNrOnAmd")?.IsVisible == true;
            if (isSetupNrVisible)
            {
                AddRootNode(nodes, "CmbSetupNr", 4, 4);
                AddRootNode(nodes, "CmbDlssNrDanielVersion", 4, 6);
            }
            else
            {
                // Linux: CmbDlssNrDanielVersion is moved to Column 1 (middle, under Profile)
                AddRootNode(nodes, "CmbDlssNrDanielVersion", 4, 4);
            }
            AddRootNode(nodes, "CmbAmdNrBridgeVersion", 4, 6);
            AddDlssgSm86NavigationNodes(nodes);

            // Row 5: Uninstall
            AddRootNode(nodes, "BtnUninstall", 5, 6);

            // Row 6: Bottom actions
            AddRootNode(nodes, "BtnOpenFolder", 6, 0);
            AddRootNode(nodes, "BtnFolderCleanup", 6, 2);
            AddRootNode(nodes, "BtnInstallManual", 6, 4);
            AddRootNode(nodes, "BtnInstall", 6, 6);

            return nodes;
        }

        private void AddRootNode(List<NavigationNode> nodes, string controlName, int row, int col)
        {
            var control = this.FindControl<Control>(controlName);
            if (control == null || !control.IsVisible || !control.IsEnabled || !control.Focusable)
                return;

            nodes.Add(new NavigationNode(controlName, control, row, col));
        }

        private NavigationNode? ResolveFocusedNode(IInputElement? focused, List<NavigationNode> nodes)
        {
            if (focused is not Visual focusedVisual) return null;

            foreach (var node in nodes)
            {
                var candidate = node.Control;
                if (focusedVisual == candidate || focusedVisual.GetVisualAncestors().Contains(candidate))
                    return node;
            }

            return null;
        }

        private NavigationNode? FindGridDirectionTarget(NavigationNode current, List<NavigationNode> nodes, NavigationDirection direction)
        {
            var explicitCandidates = GetRootNeighborCandidates(current.Name, direction);
            foreach (var targetName in explicitCandidates)
            {
                var explicitTarget = nodes.FirstOrDefault(n => string.Equals(n.Name, targetName, StringComparison.Ordinal));
                if (explicitTarget != null)
                    return explicitTarget;
            }

            NavigationNode? best = null;
            int bestScore = int.MaxValue;

            foreach (var candidate in nodes)
            {
                if (ReferenceEquals(candidate.Control, current.Control))
                    continue;

                if (IsTabButton(candidate.Name)
                    && !IsTabButton(current.Name)
                    && !string.Equals(current.Name, "CmbOptiVersion", StringComparison.Ordinal)
                    && !string.Equals(current.Name, "CmbExtrasVersion", StringComparison.Ordinal))
                {
                    continue;
                }

                int rowDelta = candidate.Row - current.Row;
                int colDelta = candidate.Col - current.Col;

                int primary;
                int secondary;

                switch (direction)
                {
                    case NavigationDirection.Right:
                        primary = colDelta;
                        secondary = Math.Abs(rowDelta);
                        break;

                    case NavigationDirection.Left:
                        primary = -colDelta;
                        secondary = Math.Abs(rowDelta);
                        break;

                    case NavigationDirection.Down:
                        primary = rowDelta;
                        secondary = Math.Abs(colDelta);
                        break;

                    default:
                        primary = -rowDelta;
                        secondary = Math.Abs(colDelta);
                        break;
                }

                if (primary <= 0)
                    continue;

                int score = primary * 10 + secondary;
                if (score < bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }

            return best;
        }

        private static bool IsOptiTabButton(string controlName)
        {
            return string.Equals(controlName, "BtnOptiStable", StringComparison.Ordinal)
                   || string.Equals(controlName, "BtnOptiBeta", StringComparison.Ordinal)
                   || string.Equals(controlName, "BtnOptiNightly", StringComparison.Ordinal)
                   || string.Equals(controlName, "BtnOptiCustom", StringComparison.Ordinal);
        }

        private static bool IsTabButton(string controlName)
        {
            return IsOptiTabButton(controlName)
                   || string.Equals(controlName, "BtnExtrasInt8", StringComparison.Ordinal)
                   || string.Equals(controlName, "BtnExtrasFp8", StringComparison.Ordinal);
        }

        private IEnumerable<string> GetRootNeighborCandidates(string currentName, NavigationDirection direction)
        {
            if (string.Equals(currentName, "CmbOptiVersion", StringComparison.Ordinal)
                && direction == NavigationDirection.Up)
            {
                var preferred = GetPreferredOptiTabButtonName();
                if (!string.IsNullOrEmpty(preferred))
                    return new[] { preferred };
            }

            bool isSetupNrVisible = this.FindControl<Control>("PanelDlssNrOnAmd")?.IsVisible == true;

            if (GetDlssgSm86NeighborCandidates(currentName, direction) is { } dlssgSm86Candidates)
                return dlssgSm86Candidates;

            return (currentName, direction) switch
            {
                // Left Column
                ("BtnEditImage", NavigationDirection.Down) => new[] { "BtnEditTitle" },
                ("BtnEditImage", NavigationDirection.Right) => new[] { "BtnOptiStable", "CmbOptiVersion" },

                ("BtnEditTitle", NavigationDirection.Up) => new[] { "BtnEditImage" },
                ("BtnEditTitle", NavigationDirection.Down) => new[] { "BtnOpenFolder" },
                ("BtnEditTitle", NavigationDirection.Right) => new[] { "CmbOptiVersion", "CmbOptiPatcherVersion" },

                ("BtnOpenFolder", NavigationDirection.Up) => new[] { "BtnEditTitle" },
                ("BtnOpenFolder", NavigationDirection.Right) => new[] { "BtnFolderCleanup", "BtnFrameGeneration" },

                // Top Tabs
                ("BtnOptiStable", NavigationDirection.Left) => new[] { "BtnEditImage" },
                ("BtnOptiStable", NavigationDirection.Right) => new[] { "BtnOptiBeta", "BtnOptiNightly", "BtnExtrasInt8" },
                ("BtnOptiStable", NavigationDirection.Down) => new[] { "CmbOptiVersion" },

                ("BtnOptiBeta", NavigationDirection.Left) => new[] { "BtnOptiStable" },
                ("BtnOptiBeta", NavigationDirection.Right) => new[] { "BtnOptiNightly", "BtnExtrasInt8" },
                ("BtnOptiBeta", NavigationDirection.Down) => new[] { "CmbOptiVersion" },

                ("BtnOptiNightly", NavigationDirection.Left) => new[] { "BtnOptiBeta", "BtnOptiStable" },
                ("BtnOptiNightly", NavigationDirection.Right) => new[] { "BtnExtrasInt8", "BtnExtrasFp8", "CmbInjectionMethod" },
                ("BtnOptiNightly", NavigationDirection.Down) => new[] { "CmbOptiVersion" },

                ("BtnOptiCustom", NavigationDirection.Left) => new[] { "BtnOptiNightly", "BtnOptiBeta" },
                ("BtnOptiCustom", NavigationDirection.Right) => new[] { "BtnExtrasInt8" },
                ("BtnOptiCustom", NavigationDirection.Down) => new[] { "CmbOptiVersion" },

                ("BtnExtrasInt8", NavigationDirection.Left) => new[] { "BtnOptiNightly", "BtnOptiBeta", "BtnOptiStable" },
                ("BtnExtrasInt8", NavigationDirection.Right) => new[] { "BtnExtrasFp8", "CmbInjectionMethod", "BtnClose" },
                ("BtnExtrasInt8", NavigationDirection.Down) => new[] { "CmbExtrasVersion" },

                ("BtnExtrasFp8", NavigationDirection.Left) => new[] { "BtnExtrasInt8" },
                ("BtnExtrasFp8", NavigationDirection.Right) => new[] { "CmbInjectionMethod", "BtnClose" },
                ("BtnExtrasFp8", NavigationDirection.Down) => new[] { "CmbExtrasVersion" },

                ("BtnClose", NavigationDirection.Left) => new[] { "BtnExtrasFp8", "BtnExtrasInt8", "BtnOptiNightly" },
                ("BtnClose", NavigationDirection.Down) => new[] { "CmbInjectionMethod", "CmbUpscalingQuality" },

                // Row 1: OptiScaler / FSR 4 Swap / Injection
                ("CmbOptiVersion", NavigationDirection.Left) => new[] { "BtnEditTitle", "BtnEditImage" },
                ("CmbOptiVersion", NavigationDirection.Right) => new[] { "CmbExtrasVersion" },
                ("CmbOptiVersion", NavigationDirection.Down) => new[] { "CmbOptiPatcherVersion" },

                ("CmbExtrasVersion", NavigationDirection.Up) => new[] { "BtnExtrasInt8", "BtnExtrasFp8" },
                ("CmbExtrasVersion", NavigationDirection.Left) => new[] { "CmbOptiVersion" },
                ("CmbExtrasVersion", NavigationDirection.Right) => new[] { "CmbInjectionMethod", "CmbFakenvapiVersion" },
                ("CmbExtrasVersion", NavigationDirection.Down) => new[] { "CmbOutputUpscaler" },

                ("CmbInjectionMethod", NavigationDirection.Up) => new[] { "BtnExtrasFp8", "BtnExtrasInt8", "BtnClose" },
                ("CmbInjectionMethod", NavigationDirection.Left) => new[] { "CmbExtrasVersion" },
                ("CmbInjectionMethod", NavigationDirection.Right) => new[] { "BtnClose" },
                ("CmbInjectionMethod", NavigationDirection.Down) => new[] { "CmbUpscalingQuality" },

                ("CmbFakenvapiVersion", NavigationDirection.Left) => new[] { "CmbExtrasVersion" },
                ("CmbFakenvapiVersion", NavigationDirection.Down) => new[] { "CmbNukemFGVersion", "CmbUpscalingQuality" },

                // Row 2: OptiPatcher / Output Upscaler / Upscaling Quality
                ("CmbOptiPatcherVersion", NavigationDirection.Up) => new[] { "CmbOptiVersion" },
                ("CmbOptiPatcherVersion", NavigationDirection.Left) => new[] { "BtnEditTitle" },
                ("CmbOptiPatcherVersion", NavigationDirection.Right) => new[] { "CmbOutputUpscaler" },
                ("CmbOptiPatcherVersion", NavigationDirection.Down) => new[] { "BtnFrameGeneration" },

                ("CmbOutputUpscaler", NavigationDirection.Up) => new[] { "CmbExtrasVersion" },
                ("CmbOutputUpscaler", NavigationDirection.Left) => new[] { "CmbOptiPatcherVersion" },
                ("CmbOutputUpscaler", NavigationDirection.Right) => new[] { "CmbUpscalingQuality", "CmbNukemFGVersion" },
                ("CmbOutputUpscaler", NavigationDirection.Down) => new[] { "CmbProfile" },

                ("CmbUpscalingQuality", NavigationDirection.Up) => new[] { "CmbInjectionMethod", "CmbNukemFGVersion" },
                ("CmbUpscalingQuality", NavigationDirection.Left) => new[] { "CmbOutputUpscaler" },
                ("CmbUpscalingQuality", NavigationDirection.Down) => new[] { "CmbSpoofing" },

                ("CmbNukemFGVersion", NavigationDirection.Up) => new[] { "CmbFakenvapiVersion", "CmbInjectionMethod" },
                ("CmbNukemFGVersion", NavigationDirection.Left) => new[] { "CmbOptiPatcherVersion" },
                ("CmbNukemFGVersion", NavigationDirection.Right) => new[] { "CmbUpscalingQuality" },
                ("CmbNukemFGVersion", NavigationDirection.Down) => new[] { "CmbSpoofing" },

                // Row 3: Frame Generation / Profile / Spoofing
                ("BtnFrameGeneration", NavigationDirection.Up) => new[] { "CmbOptiPatcherVersion" },
                ("BtnFrameGeneration", NavigationDirection.Left) => new[] { "BtnEditTitle", "BtnOpenFolder" },
                ("BtnFrameGeneration", NavigationDirection.Right) => new[] { "CmbProfile" },
                ("BtnFrameGeneration", NavigationDirection.Down) => new[] { "CmbRenodxVersion", "BtnFolderCleanup" },

                ("CmbProfile", NavigationDirection.Up) => new[] { "CmbOutputUpscaler" },
                ("CmbProfile", NavigationDirection.Left) => new[] { "BtnFrameGeneration" },
                ("CmbProfile", NavigationDirection.Right) => new[] { "CmbSpoofing" },
                ("CmbProfile", NavigationDirection.Down) => isSetupNrVisible
                    ? new[] { "CmbSetupNr", "BtnInstallManual" }
                    : new[] { "CmbDlssNrDanielVersion", "BtnInstallManual" },

                ("CmbSpoofing", NavigationDirection.Up) => new[] { "CmbUpscalingQuality" },
                ("CmbSpoofing", NavigationDirection.Left) => new[] { "CmbProfile" },
                ("CmbSpoofing", NavigationDirection.Down) => isSetupNrVisible
                    ? new[] { "CmbDlssNrDanielVersion", "CmbSetupNr", "BtnUninstall", "BtnInstall" }
                    : new[] { "BtnUninstall", "BtnInstall" },

                // Row 4: Experimental Zone
                ("CmbRenodxVersion", NavigationDirection.Up) => new[] { "BtnFrameGeneration" },
                ("CmbRenodxVersion", NavigationDirection.Left) => new[] { "BtnOpenFolder" },
                ("CmbRenodxVersion", NavigationDirection.Right) => isSetupNrVisible
                    ? new[] { "CmbSetupNr" }
                    : new[] { "CmbDlssNrDanielVersion" },
                ("CmbRenodxVersion", NavigationDirection.Down) => new[] { "BtnFolderCleanup" },

                ("CmbSetupNr", NavigationDirection.Up) => new[] { "CmbProfile" },
                ("CmbSetupNr", NavigationDirection.Left) => new[] { "CmbRenodxVersion" },
                ("CmbSetupNr", NavigationDirection.Right) => new[] { "CmbDlssNrDanielVersion", "BtnUninstall", "BtnInstall" },
                ("CmbSetupNr", NavigationDirection.Down) => new[] { "BtnInstallManual" },

                ("CmbDlssNrDanielVersion", NavigationDirection.Up) => isSetupNrVisible
                    ? new[] { "CmbSpoofing" }
                    : new[] { "CmbProfile" },
                ("CmbDlssNrDanielVersion", NavigationDirection.Left) => isSetupNrVisible
                    ? new[] { "CmbSetupNr" }
                    : new[] { "CmbRenodxVersion" },
                ("CmbDlssNrDanielVersion", NavigationDirection.Right) => new[] { "BtnUninstall", "BtnInstall" },
                ("CmbDlssNrDanielVersion", NavigationDirection.Down) => isSetupNrVisible
                    ? new[] { "CmbAmdNrBridgeVersion", "BtnUninstall", "BtnInstall" }
                    : new[] { "BtnInstallManual" },

                ("CmbAmdNrBridgeVersion", NavigationDirection.Up) => new[] { "CmbDlssNrDanielVersion", "CmbSpoofing" },
                ("CmbAmdNrBridgeVersion", NavigationDirection.Left) => isSetupNrVisible
                    ? new[] { "CmbSetupNr" }
                    : new[] { "CmbDlssNrDanielVersion" },
                ("CmbAmdNrBridgeVersion", NavigationDirection.Down) => new[] { "BtnUninstall", "BtnInstall" },

                // Row 5: Uninstall
                ("BtnUninstall", NavigationDirection.Up) => isSetupNrVisible
                    ? new[] { "CmbAmdNrBridgeVersion", "CmbDlssNrDanielVersion", "CmbSpoofing" }
                    : new[] { "CmbSpoofing", "CmbDlssNrDanielVersion" },
                ("BtnUninstall", NavigationDirection.Left) => isSetupNrVisible
                    ? new[] { "BtnInstallManual", "BtnFolderCleanup" }
                    : new[] { "CmbDlssNrDanielVersion", "BtnInstallManual", "BtnFolderCleanup" },
                ("BtnUninstall", NavigationDirection.Down) => new[] { "BtnInstall" },

                // Row 6: Bottom Actions
                ("BtnFolderCleanup", NavigationDirection.Up) => new[] { "CmbRenodxVersion", "BtnFrameGeneration" },
                ("BtnFolderCleanup", NavigationDirection.Left) => new[] { "BtnOpenFolder" },
                ("BtnFolderCleanup", NavigationDirection.Right) => new[] { "BtnInstallManual" },

                ("BtnInstallManual", NavigationDirection.Up) => isSetupNrVisible
                    ? new[] { "CmbSetupNr", "CmbProfile" }
                    : new[] { "CmbDlssNrDanielVersion", "CmbProfile" },
                ("BtnInstallManual", NavigationDirection.Left) => new[] { "BtnFolderCleanup" },
                ("BtnInstallManual", NavigationDirection.Right) => new[] { "BtnInstall" },

                ("BtnInstall", NavigationDirection.Up) => isSetupNrVisible
                    ? new[] { "BtnUninstall", "CmbAmdNrBridgeVersion", "CmbDlssNrDanielVersion", "CmbSpoofing" }
                    : new[] { "BtnUninstall", "CmbSpoofing", "CmbDlssNrDanielVersion" },
                ("BtnInstall", NavigationDirection.Left) => new[] { "BtnInstallManual" },

                _ => Array.Empty<string>()
            };
        }

        private string GetPreferredOptiTabButtonName()
        {
            var stable = this.FindControl<Button>("BtnOptiStable");
            var beta = this.FindControl<Button>("BtnOptiBeta");
            var nightly = this.FindControl<Button>("BtnOptiNightly");

            if (nightly?.IsVisible == true && nightly.IsEnabled && nightly.Classes.Contains("BtnPrimary"))
                return "BtnOptiNightly";

            if (beta?.IsVisible == true && beta.IsEnabled && beta.Classes.Contains("BtnPrimary"))
                return "BtnOptiBeta";

            if (stable?.IsVisible == true && stable.IsEnabled)
                return "BtnOptiStable";

            if (beta?.IsVisible == true && beta.IsEnabled)
                return "BtnOptiBeta";

            return string.Empty;
        }

        private bool MoveFocusInVisualSurface(NavigationDirection direction)
        {
            var focusables = GetFocusableElementsInActiveSurface();
            if (focusables.Count == 0) return false;

            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

            var current = ResolveFocusedControl(focused, focusables);
            if (current == null)
            {
                FocusControl(focusables[0]);
                return true;
            }

            var strict = FindDirectionalCandidate(current, focusables, direction, strictCone: true);
            var target = strict ?? FindDirectionalCandidate(current, focusables, direction, strictCone: false);
            if (target == null) return false;

            FocusControl(target);
            return true;
        }

        private Control? ResolveFocusedControl(IInputElement? focused, List<Control> focusables)
        {
            if (focused is not Visual focusedVisual) return null;

            foreach (var candidate in focusables)
            {
                if (focusedVisual == candidate || focusedVisual.GetVisualAncestors().Contains(candidate))
                    return candidate;
            }

            return null;
        }

        private Control? FindDirectionalCandidate(Control current, List<Control> focusables, NavigationDirection direction, bool strictCone)
        {
            var currentCenter = GetControlCenter(current);
            if (currentCenter == null) return null;

            Control? best = null;
            double bestScore = double.MaxValue;
            double coneRatio = strictCone ? 1.2 : 4.0;

            foreach (var candidate in focusables)
            {
                if (ReferenceEquals(candidate, current))
                    continue;

                var candidateCenter = GetControlCenter(candidate);
                if (candidateCenter == null)
                    continue;

                double dx = candidateCenter.Value.X - currentCenter.Value.X;
                double dy = candidateCenter.Value.Y - currentCenter.Value.Y;

                double primary;
                double secondary;

                switch (direction)
                {
                    case NavigationDirection.Right:
                        primary = dx;
                        secondary = Math.Abs(dy);
                        break;

                    case NavigationDirection.Left:
                        primary = -dx;
                        secondary = Math.Abs(dy);
                        break;

                    case NavigationDirection.Down:
                        primary = dy;
                        secondary = Math.Abs(dx);
                        break;

                    default:
                        primary = -dy;
                        secondary = Math.Abs(dx);
                        break;
                }

                if (primary <= 2)
                    continue;

                if (secondary > primary * coneRatio)
                    continue;

                // Strongly favor controls aligned with the requested axis.
                double score = (primary * 1.0) + (secondary * 4.0);
                if (score < bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }

            return best;
        }

        private Point? GetControlCenter(Control control)
        {
            var localCenter = new Point(control.Bounds.Width / 2.0, control.Bounds.Height / 2.0);
            return control.TranslatePoint(localCenter, this);
        }

        private void FocusFirstActiveElement()
        {
            if (!IsAnyModalVisible())
            {
                var nodes = GetRootNavigationNodes();
                var preferred = nodes.FirstOrDefault(n => n.Name == "BtnOptiStable")
                             ?? nodes.FirstOrDefault(n => n.Name == "CmbOptiVersion")
                             ?? nodes.OrderBy(n => n.Row).ThenBy(n => n.Col).FirstOrDefault();
                if (preferred != null)
                {
                    FocusControl(preferred.Control);
                    return;
                }
            }

            var focusables = GetFocusableElementsInActiveSurface();
            if (focusables.Count == 0) return;
            FocusControl(focusables[0]);
        }

        private List<Control> GetFocusableElementsInActiveSurface()
        {
            var surface = GetActiveSurface();
            if (surface == null) return new List<Control>();

            return surface.GetVisualDescendants()
                .OfType<Control>()
                .Where(control => control.IsVisible
                                  && control.IsEnabled
                                  && control.Focusable
                                  && control is not ScrollViewer
                                  && control is not ScrollBar)
                .ToList();
        }

        private static void FocusControl(Control control)
        {
            // The options area scrolls on small screens — keep the gamepad-focused control visible.
            control.BringIntoView();
            control.Focus(NavigationMethod.Directional);
        }

        private bool HandleOpenComboBoxInput(GamepadButton button)
        {
            var openCombo = GetOpenedComboBox();

            if (openCombo == null) return false;

            switch (button)
            {
                case GamepadButton.DPadDown:
                case GamepadButton.ThumbLeftDown:
                    SimulateKey(Key.Down);
                    return true;

                case GamepadButton.DPadUp:
                case GamepadButton.ThumbLeftUp:
                    SimulateKey(Key.Up);
                    return true;

                case GamepadButton.A:
                    SimulateKey(Key.Enter);
                    return true;

                case GamepadButton.B:
                case GamepadButton.ThumbRightLeft:
                    openCombo.IsDropDownOpen = false;
                    SimulateKey(Key.Escape);
                    return true;
            }

            // Unhandled buttons must fall through to normal navigation instead of being swallowed.
            return false;
        }

        private ComboBox? GetOpenedComboBox()
        {
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

            if (focused is ComboBox focusedCombo
                && focusedCombo.IsVisible
                && focusedCombo.IsEnabled
                && focusedCombo.IsDropDownOpen)
            {
                return focusedCombo;
            }

            if (focused is Visual focusedVisual)
            {
                var ancestorCombo = focusedVisual.GetVisualAncestors()
                    .OfType<ComboBox>()
                    .FirstOrDefault(c => c.IsVisible && c.IsEnabled && c.IsDropDownOpen);
                if (ancestorCombo != null)
                    return ancestorCombo;
            }

            // Generic scan covers every ComboBox in the window (including ones not in the legacy
            // name list below, e.g. CmbSpoofing/CmbRenodxVersion/CmbSetupNr/CmbFgRoute).
            var anyOpen = this.GetVisualDescendants()
                .OfType<ComboBox>()
                .FirstOrDefault(c => c.IsVisible && c.IsEnabled && c.IsDropDownOpen);
            if (anyOpen != null)
                return anyOpen;

            var comboNames = new[]
            {
                "CmbOptiVersion",
                "CmbExtrasVersion",
                "CmbFakenvapiVersion",
                "CmbInjectionMethod",
                "CmbOptiPatcherVersion",
                "CmbNukemFGVersion",
                "CmbProfile"
            };

            foreach (var name in comboNames)
            {
                var combo = this.FindControl<ComboBox>(name);
                if (combo?.IsVisible == true && combo.IsEnabled && combo.IsDropDownOpen)
                    return combo;
            }

            return null;
        }

        private void HandleBackAction()
        {
            if (!IsAnyModalVisible())
            {
                SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(HandleBackAction));
                return;
            }

            if (TryActivateButton("BtnCoverCancel")) return;
            if (TryActivateButton("BtnCorruptCancel")) return;
            if (TryActivateButton("BtnConfirmFolderCleanupNo")) return;
            if (TryActivateButton("BtnConfirmUninstallNo")) return;

            SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(HandleBackAction));
        }

        private bool IsAnyModalVisible()
        {
            return this.FindControl<Grid>("BdCoverModal")?.IsVisible == true
                   || this.FindControl<Grid>("BdConfirmCorruptInstall")?.IsVisible == true
                   || this.FindControl<Grid>("BdConfirmFolderCleanup")?.IsVisible == true
                   || this.FindControl<Grid>("BdConfirmUninstall")?.IsVisible == true;
        }

        private bool TryActivateButton(string name)
        {
            var button = this.FindControl<Button>(name);
            if (button == null || !button.IsVisible || !button.IsEnabled) return false;

            button.Focus(NavigationMethod.Directional);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return true;
        }

        private void ActivateFocusedElement()
        {
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            if (focused == null) return;

            if (focused is ComboBox combo)
            {
                combo.IsDropDownOpen = !combo.IsDropDownOpen;
                return;
            }

            if (focused is Button button)
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                return;
            }

            if (focused is Visual focusedVisual)
            {
                var ancestorButton = focusedVisual.GetVisualAncestors().OfType<Button>().FirstOrDefault();
                if (ancestorButton != null)
                {
                    ancestorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    return;
                }
            }

            SimulateKey(Key.Enter);
        }

        private void SimulateKey(Key key, KeyModifiers modifiers = KeyModifiers.None)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            var focused = topLevel?.FocusManager?.GetFocusedElement();
            var target = (focused as Interactive) ?? this;

            target.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = key,
                Source = target,
                KeyModifiers = modifiers
            });
        }

        internal static ComboBoxItem BuildVersionItem(string ver, bool isBeta, bool isLatest, string? tag = null)
        {
            // Foreground must be explicit: this TextBlock is built in code with no XAML ancestor to
            // inherit from, so it falls back to the framework's default (black) — invisible against
            // the popup's dark background. Reused everywhere BuildVersionItem is called (main
            // OptiScaler/Extras/OptiPatcher selectors, Setup NR's danielblnc/fork selectors, Bulk
            // Install, Manage Default Versions), so the fix applies uniformly.
            var textFg = Application.Current?.TryFindResource("BrTextPrimary", out var fgRes) == true && fgRes is IBrush fgBrush
                ? fgBrush
                : Brushes.White;
            var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock { Text = ver, Foreground = textFg, VerticalAlignment = VerticalAlignment.Center });

            if (isBeta)
            {
                var badge = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.Parse("#D4A017")),
                    Padding = new Thickness(5, 1),
                    Child = new TextBlock { Text = "BETA", FontSize = 10, Foreground = Brushes.White, FontWeight = Avalonia.Media.FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }
                };
                stack.Children.Add(badge);
            }

            if (isLatest)
            {
                var badge = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.Parse("#7C3AED")),
                    Padding = new Thickness(5, 1),
                    Child = new TextBlock { Text = "LATEST", FontSize = 10, Foreground = Brushes.White, FontWeight = Avalonia.Media.FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }
                };
                stack.Children.Add(badge);
            }

            return new ComboBoxItem { Content = stack, Tag = tag ?? ver };
        }
    }
}
