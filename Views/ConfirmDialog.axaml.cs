using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using OptiscalerClient.Models;
using Avalonia.Markup.Xaml;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace OptiscalerClient.Views
{
    public partial class ConfirmDialog : DialogWindowBase
    {
        private GamepadDialogNavigationHelper? _gamepadHelper;
        private WindowChrome? _chrome;
        private WindowChromeBehavior? _chromeBehavior;
        private string? _linkUrl;
        private string? _copyableText;

        // Matches App.axaml's BrAccent (AccentPrimaryColor #8B73F8) when the resource is unavailable.
        private static readonly IBrush AccentFallbackBrush = new SolidColorBrush(Color.Parse("#8B73F8"));

        public ConfirmDialog()
        {
            InitializeComponent();
            InitializeDialogBehavior();
            HookChrome();
        }

        /// <summary>Wires the shared title bar with the dialog's animated "false" close, so the
        /// close button and gamepad B behave exactly like BtnCancel.</summary>
        private void HookChrome()
        {
            _chrome = this.FindControl<WindowChrome>("Chrome");
            if (_chrome == null) return;
            _chrome.AutoAttachBehavior = false;
            _chromeBehavior = _chrome.AttachBehavior(this, () => SafeFireAndForget.Run(() => CloseAnimated(false), context: nameof(HookChrome)), registerDim: false);
        }

        /// <summary>True once the optional third button (see <paramref name="thirdButtonText"/> on the
        /// constructor) was the one clicked — check this first after ShowDialog returns, since the
        /// bool result alone can't distinguish "third button" from "cancel" (both close as false).</summary>
        public bool ThirdButtonClicked { get; private set; }

        /// <param name="linkUrl">Optional URL rendered as a clickable hyperlink below the message
        /// (e.g. pointing a user to a wiki page to finish something manually) — opened in the
        /// default browser via Process.Start on click. Shown with <paramref name="linkText"/> as
        /// its label, or the raw URL itself if that's left null.</param>
        /// <param name="thirdButtonText">Optional label for a third action button between Cancel and
        /// Confirm (e.g. "Continue" for "I already handled this myself") — hidden when left null.
        /// Closes with a false result like Cancel; check <see cref="ThirdButtonClicked"/> to tell them
        /// apart.</param>
        public ConfirmDialog(Window? owner, string title, string message, bool isAlert = false, string? iconOverride = null, string? confirmText = null, string? linkUrl = null, string? linkText = null, string? thirdButtonText = null, string? badgeText = null, string? copyableText = null)
        {
            InitializeComponent();
            InitializeDialogBehavior(owner, dimOwner: true, centerOnOwner: false, suspendOwnerGamepad: true);
            HookChrome();

            // 100% Flicker-free startup strategy:
            // 1. Invisible and at targeted position before becoming visible.
            // 2. No SystemDecorations to avoid OS frame jumps.
            this.Opacity = 0;
            this.Position = owner?.Position ?? new PixelPoint(0, 0); // Temporary but doesn't matter yet

            if (owner != null)
            {
                var scaling = owner.DesktopScaling;
                double dialogW = 440 * scaling;
                double dialogH = 220 * scaling;

                var x = owner.Position.X + (owner.Bounds.Width * scaling - dialogW) / 2;
                var y = owner.Position.Y + (owner.Bounds.Height * scaling - dialogH) / 2;

                this.Position = new PixelPoint((int)Math.Max(0, x), (int)Math.Max(0, y));
            }

            var txtMessage = this.FindControl<TextBlock>("TxtMessage");
            var btnCancel = this.FindControl<Button>("BtnCancel");
            var btnConfirm = this.FindControl<Button>("BtnConfirm");

            if (_chrome != null) _chrome.Title = title;
            if (txtMessage != null) txtMessage.Text = message;

            _linkUrl = linkUrl;
            var txtLink = this.FindControl<TextBlock>("TxtLink");
            if (txtLink != null && !string.IsNullOrEmpty(linkUrl))
            {
                txtLink.Text = linkText ?? linkUrl;
                txtLink.IsVisible = true;
            }

            var badgeInfo = this.FindControl<Border>("BadgeInfo");
            var txtBadge = this.FindControl<TextBlock>("TxtBadge");
            if (badgeInfo != null && txtBadge != null && !string.IsNullOrEmpty(badgeText))
            {
                txtBadge.Text = badgeText;
                badgeInfo.IsVisible = true;
            }

            _copyableText = copyableText;
            var pnlCopyable = this.FindControl<Border>("PnlCopyable");
            var txtCopyable = this.FindControl<SelectableTextBlock>("TxtCopyable");
            if (pnlCopyable != null && txtCopyable != null && !string.IsNullOrEmpty(copyableText))
            {
                txtCopyable.Text = copyableText;
                pnlCopyable.IsVisible = true;
            }

            // Title-bar dragging, close button and gamepad back are owned by WindowChromeBehavior.

            var defaultIcon = isAlert ? "\uE783" : "\uF63E";
            var defaultBrush = isAlert
                ? (Application.Current?.FindResource("BrAccentWarm") as IBrush ?? Brushes.Orange)
                : (Application.Current?.FindResource("BrAccent") as IBrush ?? AccentFallbackBrush);

            if (isAlert)
            {
                if (btnCancel != null) btnCancel.IsVisible = false;

                if (btnConfirm != null)
                {
                    btnConfirm.Content = Application.Current?.TryFindResource("TxtGotIt", out var res) == true ? res?.ToString() ?? "Got it" : "Got it";
                }
            }
            else if (confirmText != null && btnConfirm != null)
            {
                btnConfirm.Content = confirmText;
            }

            var btnThird = this.FindControl<Button>("BtnThird");
            if (!isAlert && thirdButtonText != null && btnThird != null)
            {
                btnThird.Content = thirdButtonText;
                btnThird.IsVisible = true;
            }

            if (_chrome != null)
            {
                _chrome.Icon = iconOverride ?? defaultIcon;
                _chrome.IconBrush = iconOverride != null
                    ? (Application.Current?.FindResource("BrAccent") as IBrush ?? AccentFallbackBrush)
                    : defaultBrush;
            }

            this.Opened += (s, e) =>
            {
                // Force OS-level activation for this borderless (SystemDecorations="None")
                // window. Without it, the very first click after the dialog appears can be
                // consumed by Windows just to activate the window instead of reaching the
                // button underneath the cursor — most noticeable on BtnConfirm, since the
                // dialog opens centered over the owner where the mouse already sits after
                // clicking the triggering action.
                this.Activate();

                this.Opacity = 1;
                var rootPanel = this.FindControl<Panel>("RootPanel");
                if (rootPanel != null)
                {
                    AnimationHelper.SetupPanelTransition(rootPanel);
                    rootPanel.Opacity = 1;
                }
                if (_gamepadHelper == null)
                {
                    _gamepadHelper = new GamepadDialogNavigationHelper(this, null);
                    _gamepadHelper.GamepadModeActiveChanged += OnGamepadModeActiveChanged;

                    // Start already in whatever mode the owner window was in,
                    // instead of always defaulting to mouse mode until the
                    // user presses something inside this new dialog — see
                    // gamepad_implementation_log.md, section 25.
                    if (owner is IGamepadInputHost seedHost)
                        _gamepadHelper.SeedGamepadModeActive(seedHost.IsGamepadModeActive);

                    // 'B' now goes through the shared behavior's animated false-close,
                    // matching the title-bar close button and BtnCancel.
                    _chromeBehavior?.AttachGamepadBack(_gamepadHelper, () => SafeFireAndForget.Run(() => CloseAnimated(false), context: nameof(HookChrome)));
                }

                // Give an explicit starting focus so the first D-Pad/A press
                // has a predictable target instead of relying on whatever
                // (if anything) Avalonia auto-focused on open.
                (btnConfirm ?? btnCancel)?.Focus(NavigationMethod.Directional);

                // Owner gamepad suspension is handled by DialogWindowBase for the
                // exact lifetime of the dialog (see InitializeDialogBehavior).
            };

            this.Closed += (s, e) =>
            {
                if (_gamepadHelper != null)
                    _gamepadHelper.GamepadModeActiveChanged -= OnGamepadModeActiveChanged;
                _gamepadHelper?.Dispose();
                _gamepadHelper = null;
            };
        }

        private CheckBox[] _optionBoxes = [];

        /// <summary>Checked state of each option passed to <see cref="SetOptions"/>, in order.</summary>
        public bool[] SelectedOptions => _optionBoxes.Select(b => b.IsChecked == true).ToArray();

        /// <summary>
        /// Shows a list of checkboxes below the message, each with an optional trailing badge (e.g. a
        /// size). Confirm is disabled while none is checked. <paramref name="badgeForSelection"/> and
        /// <paramref name="noticeForSelection"/>, when given, recompute the info pill and the notice
        /// box on every change; returning null hides them.
        /// </summary>
        public void SetOptions(IReadOnlyList<(string Label, string? Badge, bool IsChecked)> options,
            Func<bool[], string?>? badgeForSelection = null, Func<bool[], string?>? noticeForSelection = null)
        {
            var pnlOptions = this.FindControl<StackPanel>("PnlOptions");
            if (pnlOptions == null) return;

            _optionBoxes = options.Select(o => new CheckBox { Content = BuildOptionContent(o.Label, o.Badge), IsChecked = o.IsChecked }).ToArray();
            pnlOptions.Children.Clear();
            pnlOptions.Children.AddRange(_optionBoxes);
            pnlOptions.IsVisible = _optionBoxes.Length > 0;

            void Refresh()
            {
                var selected = SelectedOptions;
                var btnConfirm = this.FindControl<Button>("BtnConfirm");
                if (btnConfirm != null) btnConfirm.IsEnabled = selected.Any(s => s);

                if (badgeForSelection != null)
                {
                    var text = badgeForSelection(selected);
                    var txtBadge = this.FindControl<TextBlock>("TxtBadge");
                    var badgeInfo = this.FindControl<Border>("BadgeInfo");
                    if (txtBadge != null) txtBadge.Text = text;
                    if (badgeInfo != null) badgeInfo.IsVisible = !string.IsNullOrEmpty(text);
                }

                if (noticeForSelection != null)
                {
                    var text = noticeForSelection(selected);
                    var txtNotice = this.FindControl<TextBlock>("TxtNotice");
                    var pnlNotice = this.FindControl<Border>("PnlNotice");
                    if (txtNotice != null) txtNotice.Text = text;
                    if (pnlNotice != null) pnlNotice.IsVisible = !string.IsNullOrEmpty(text);
                }
            }

            foreach (var box in _optionBoxes)
                box.IsCheckedChanged += (_, _) => Refresh();
            Refresh();
        }

        private static Control BuildOptionContent(string label, string? badge)
        {
            var panel = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
            panel.Children.Add(new TextBlock { Text = label, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
            if (!string.IsNullOrEmpty(badge))
            {
                panel.Children.Add(new Border
                {
                    Background = Application.Current?.FindResource("BrBgElevated") as IBrush,
                    BorderBrush = Application.Current?.FindResource("BrBorderSubtle") as IBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(8, 1),
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = badge,
                        FontSize = 11,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = Application.Current?.FindResource("BrAccent") as IBrush,
                    },
                });
            }
            return panel;
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void OnGamepadModeActiveChanged(object? sender, bool isGamepadModeActive)
        {
            // The X -> B badge swap now lives in the shared title bar control.
            _chromeBehavior?.SetGamepadModeActive(isGamepadModeActive);
        }

        private bool _isAnimatingClose = false;

        private async void BtnCopy_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrEmpty(_copyableText)) return;
                try
                {
                    var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                    if (clipboard == null) return;
                    await clipboard.SetTextAsync(_copyableText);

                    // Brief "copied" feedback instead of a toast — this dialog is modal, so a checkmark
                    // on the button itself is seen immediately without competing for attention.
                    var icon = this.FindControl<TextBlock>("TxtCopyIcon");
                    if (icon != null)
                    {
                        var original = icon.Text;
                        icon.Text = "✓";
                        await Task.Delay(1200);
                        if (icon.Text == "✓") icon.Text = original;
                    }
                }
                catch (Exception ex) { DebugWindow.Log($"[ConfirmDialog] Clipboard copy failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnCopy_Click));
            }
        }

        private void TxtLink_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (string.IsNullOrEmpty(_linkUrl)) return;
            try { Process.Start(new ProcessStartInfo { FileName = _linkUrl, UseShellExecute = true }); }
            catch (Exception ex) { DebugWindow.Log($"[ConfirmDialog] Failed to open link '{_linkUrl}': {ex.Message}"); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                SafeFireAndForget.Run(() => CloseAnimated(false), context: nameof(OnKeyDown));
                return;
            }
            if (e.Key == Key.Enter)
            {
                var confirm = this.FindControl<Button>("BtnConfirm");
                if (confirm is { IsVisible: true, IsEnabled: true })
                {
                    e.Handled = true;
                    SafeFireAndForget.Run(() => CloseAnimated(true), context: nameof(OnKeyDown));
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => SafeFireAndForget.Run(() => CloseAnimated(false), context: nameof(BtnCancel_Click));
        private void BtnConfirm_Click(object sender, RoutedEventArgs e) => SafeFireAndForget.Run(() => CloseAnimated(true), context: nameof(BtnConfirm_Click));
        private void BtnThird_Click(object sender, RoutedEventArgs e)
        {
            ThirdButtonClicked = true;
            SafeFireAndForget.Run(() => CloseAnimated(false), context: nameof(BtnThird_Click));
        }

        private async Task CloseAnimated(bool result)
        {
            if (_isAnimatingClose) return;
            _isAnimatingClose = true;
            HideOwnerDimNow();
            var rootPanel = this.FindControl<Panel>("RootPanel");
            if (rootPanel != null) rootPanel.Opacity = 0;
            await Task.Delay(220);
            Close(result);
        }

        private static string Res(string key, string fallback) =>
            Application.Current?.TryFindResource(key, out var res) == true ? res?.ToString() ?? fallback : fallback;

        /// <summary>
        /// Post-install check shared by Manage and Quick Install: if OptiScaler.ini doesn't hold what
        /// the install wrote (GameInstallationService.VerifyIniSettings), offers to reapply it.
        /// </summary>
        public static async Task VerifyIniAfterInstallAsync(
            Window owner,
            string gameDir,
            IViewServices? viewServices = null)
        {
            var installService = (viewServices ?? AppViewServices.Default).Installations;
            var mismatches = await Task.Run(() => installService.VerifyIniSettings(gameDir));
            if (mismatches.Count == 0) return;

            var title = Res("TxtIniVerifyTitle", "Settings not applied");
            var msg = string.Format(Res("TxtIniVerifyMsg",
                "Some settings were not written to OptiScaler.ini as expected, so the game may run with a different configuration:\n\n{0}"),
                string.Join("\n", mismatches.Take(15)));
            var reapply = await new ConfirmDialog(owner, title, msg, confirmText: Res("TxtIniVerifyReapply", "Reapply")).ShowDialog<bool>(owner);
            if (!reapply) return;

            var remaining = await Task.Run(() => installService.ReapplyIniSettings(gameDir));
            if (remaining.Count == 0) return;

            var failMsg = string.Format(Res("TxtIniVerifyReapplyFailed",
                "Some settings still could not be applied. Check that OptiScaler.ini is not read-only or open in another program:\n\n{0}"),
                string.Join("\n", remaining.Take(15)));
            await new ConfirmDialog(owner, title, failMsg, isAlert: true).ShowDialog<bool>(owner);
        }
    }
}
