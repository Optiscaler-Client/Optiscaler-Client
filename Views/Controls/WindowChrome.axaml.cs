using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.VisualTree;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Views.Controls
{
    /// <summary>
    /// Reusable custom title bar for the application's borderless windows. Keeps the control
    /// names used by the original inlined title bars (TitleBar, TxtIcon, TxtTitle, TxtSubtitle,
    /// BtnCloseTop, TxtCloseIconX, BadgeCloseGamepadB) so gamepad navigation and lookups stay
    /// stable. The window-level concerns are delegated to <see cref="WindowChromeBehavior"/>.
    /// </summary>
    public partial class WindowChrome : UserControl
    {
        public static readonly StyledProperty<string> TitleProperty =
            AvaloniaProperty.Register<WindowChrome, string>(nameof(Title), string.Empty);

        public static readonly StyledProperty<string> SubtitleProperty =
            AvaloniaProperty.Register<WindowChrome, string>(nameof(Subtitle), string.Empty);

        public static readonly StyledProperty<string> IconProperty =
            AvaloniaProperty.Register<WindowChrome, string>(nameof(Icon), string.Empty);

        public static readonly StyledProperty<IBrush?> IconBrushProperty =
            AvaloniaProperty.Register<WindowChrome, IBrush?>(nameof(IconBrush));

        public static readonly StyledProperty<double> TitleFontSizeProperty =
            AvaloniaProperty.Register<WindowChrome, double>(nameof(TitleFontSize), 15.0);

        public static readonly StyledProperty<FontWeight> TitleFontWeightProperty =
            AvaloniaProperty.Register<WindowChrome, FontWeight>(nameof(TitleFontWeight), FontWeight.Bold);

        public static readonly StyledProperty<TextWrapping> SubtitleTextWrappingProperty =
            AvaloniaProperty.Register<WindowChrome, TextWrapping>(nameof(SubtitleTextWrapping), TextWrapping.NoWrap);

        public static readonly StyledProperty<bool> ShowCloseButtonProperty =
            AvaloniaProperty.Register<WindowChrome, bool>(nameof(ShowCloseButton), false);

        public static readonly StyledProperty<bool> IsGamepadModeActiveProperty =
            AvaloniaProperty.Register<WindowChrome, bool>(nameof(IsGamepadModeActive), false);

        /// <summary>Optional arbitrary content shown under the title (e.g. a custom header).
        /// When set it replaces the plain title/subtitle text.</summary>
        public static readonly StyledProperty<object?> TitleContentProperty =
            AvaloniaProperty.Register<WindowChrome, object?>(nameof(TitleContent));

        /// <summary>Disable when the owning window constructs its own behavior (e.g. to supply
        /// a custom close action that preserves a dialog result or close animation).</summary>
        public static readonly StyledProperty<bool> AutoAttachBehaviorProperty =
            AvaloniaProperty.Register<WindowChrome, bool>(nameof(AutoAttachBehavior), true);

        /// <summary>Whether the auto-attached behavior should also register owner dimming.
        /// Set to false when the window already does it (e.g. DialogWindowBase).</summary>
        public static readonly StyledProperty<bool> RegisterDimProperty =
            AvaloniaProperty.Register<WindowChrome, bool>(nameof(RegisterDim), true);

        public string Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
        public string Subtitle { get => GetValue(SubtitleProperty); set => SetValue(SubtitleProperty, value); }
        public string Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
        public IBrush? IconBrush { get => GetValue(IconBrushProperty); set => SetValue(IconBrushProperty, value); }
        public double TitleFontSize { get => GetValue(TitleFontSizeProperty); set => SetValue(TitleFontSizeProperty, value); }
        public FontWeight TitleFontWeight { get => GetValue(TitleFontWeightProperty); set => SetValue(TitleFontWeightProperty, value); }
        public TextWrapping SubtitleTextWrapping { get => GetValue(SubtitleTextWrappingProperty); set => SetValue(SubtitleTextWrappingProperty, value); }
        public bool ShowCloseButton { get => GetValue(ShowCloseButtonProperty); set => SetValue(ShowCloseButtonProperty, value); }
        public bool IsGamepadModeActive { get => GetValue(IsGamepadModeActiveProperty); set => SetValue(IsGamepadModeActiveProperty, value); }
        public object? TitleContent { get => GetValue(TitleContentProperty); set => SetValue(TitleContentProperty, value); }
        public bool AutoAttachBehavior { get => GetValue(AutoAttachBehaviorProperty); set => SetValue(AutoAttachBehaviorProperty, value); }
        public bool RegisterDim { get => GetValue(RegisterDimProperty); set => SetValue(RegisterDimProperty, value); }

        /// <summary>Raised by the close button; the behavior turns it into a window close.</summary>
        public event EventHandler? CloseRequested;

        /// <summary>The behavior currently attached to this chrome (auto or explicit).</summary>
        public WindowChromeBehavior? Behavior { get; private set; }

        /// <summary>The draggable border, also registered under the original "TitleBar" name.</summary>
        internal Border? DragHandle => this.FindControl<Border>("TitleBar");

        public WindowChrome()
        {
            InitializeComponent();
            UpdatePresentation();
        }

        private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);

            if (change.Property == TitleProperty ||
                change.Property == SubtitleProperty ||
                change.Property == IconProperty ||
                change.Property == IconBrushProperty ||
                change.Property == TitleFontSizeProperty ||
                change.Property == TitleFontWeightProperty ||
                change.Property == SubtitleTextWrappingProperty ||
                change.Property == ShowCloseButtonProperty ||
                change.Property == IsGamepadModeActiveProperty ||
                change.Property == TitleContentProperty)
            {
                UpdatePresentation();
            }
        }

        private void UpdatePresentation()
        {
            var title = this.FindControl<TextBlock>("TxtTitle");
            if (title != null)
            {
                title.Text = Title;
                title.FontSize = TitleFontSize;
                title.FontWeight = TitleFontWeight;
                title.IsVisible = TitleContent == null && !string.IsNullOrEmpty(Title);
            }

            var subtitle = this.FindControl<TextBlock>("TxtSubtitle");
            if (subtitle != null)
            {
                subtitle.Text = Subtitle;
                subtitle.TextWrapping = SubtitleTextWrapping;
                subtitle.IsVisible = TitleContent == null && !string.IsNullOrEmpty(Subtitle);
            }

            var host = this.FindControl<ContentPresenter>("TitleContentHost");
            if (host != null)
            {
                host.Content = TitleContent;
                host.IsVisible = TitleContent != null;
            }

            var icon = this.FindControl<TextBlock>("TxtIcon");
            if (icon != null)
            {
                icon.Text = Icon;
                if (IconBrush != null) icon.Foreground = IconBrush;
                icon.IsVisible = !string.IsNullOrEmpty(Icon);
            }

            var close = this.FindControl<Button>("BtnCloseTop");
            if (close != null) close.IsVisible = ShowCloseButton;

            UpdateGamepadBadge();
        }

        private void UpdateGamepadBadge()
        {
            var x = this.FindControl<TextBlock>("TxtCloseIconX");
            var b = this.FindControl<Border>("BadgeCloseGamepadB");
            if (x != null) x.IsVisible = !IsGamepadModeActive;
            if (b != null) b.IsVisible = IsGamepadModeActive;
        }

        private void CloseButton_Click(object? sender, RoutedEventArgs e)
            => CloseRequested?.Invoke(this, EventArgs.Empty);

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);

            if (AutoAttachBehavior && Behavior == null && TopLevel.GetTopLevel(this) is Window window)
                AttachBehavior(window, registerDim: RegisterDim);
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            Behavior?.Dispose();
            Behavior = null;
            base.OnDetachedFromVisualTree(e);
        }

        /// <summary>Creates the shared behavior. Call before visual attachment when the window
        /// needs a custom close action; otherwise it is created automatically on attach.</summary>
        public WindowChromeBehavior AttachBehavior(Window window, Action? closeAction = null, bool registerDim = true)
        {
            if (Behavior != null) return Behavior;
            Behavior = new WindowChromeBehavior(window, this, closeAction, registerDim);
            return Behavior;
        }
    }

    /// <summary>
    /// Owns the window-level concerns that every borderless window used to reimplement in its
    /// code-behind: dragging the title bar, closing it, gamepad "B" back, and owner dim
    /// registration. A window can opt out of any of them by constructing this explicitly.
    /// </summary>
    public sealed class WindowChromeBehavior : IDisposable
    {
        private readonly Window _window;
        private readonly WindowChrome _chrome;
        private readonly Action _close;
        private readonly Border? _dragHandle;
        private GamepadDialogNavigationHelper? _gamepadHelper;
        private Func<GamepadButton, bool>? _previousNavigationHandler;
        private bool _disposed;

        public WindowChromeBehavior(Window window, WindowChrome chrome, Action? closeAction = null, bool registerDim = true)
        {
            _window = window ?? throw new ArgumentNullException(nameof(window));
            _chrome = chrome ?? throw new ArgumentNullException(nameof(chrome));
            _close = closeAction ?? new Action(() => _window.Close());
            _dragHandle = chrome.DragHandle;

            // Dim the owner for the lifetime of this window. Dialogs based on DialogWindowBase
            // register it themselves, so they pass registerDim: false.
            if (registerDim)
                DialogDimHelper.Register(_window);

            if (_dragHandle != null)
            {
                // Native drag for mouse (Aero Snap, etc.); manual screen-space drag for touch,
                // which the OS-level BeginMoveDrag never handles reliably.
                _dragHandle.PointerPressed += OnDragHandlePressed;
                WindowDragHelper.EnableDrag(_window, _dragHandle, e => e.Pointer.Type != PointerType.Mouse);
            }

            _chrome.CloseRequested += OnCloseRequested;
        }

        private void OnDragHandlePressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Pointer.Type != PointerType.Mouse) return;
            // Don't start a window drag when the close button inside the title bar was pressed.
            if (e.Source is Visual visual && visual.FindAncestorOfType<Button>(includeSelf: true) != null)
                return;
            _window.BeginMoveDrag(e);
        }

        private void OnCloseRequested(object? sender, EventArgs e) => RequestClose();

        /// <summary>Closes through the window-supplied action so dialog results and fade-outs
        /// are preserved.</summary>
        public void RequestClose() => _close();

        /// <summary>Hides the owner's dim overlay immediately (for animated closes).</summary>
        public void HideDimNow() => DialogDimHelper.HideDimNow(_window);

        /// <summary>Keeps the X/B close-button badge in sync with the window's gamepad helper.</summary>
        public void SetGamepadModeActive(bool active) => _chrome.IsGamepadModeActive = active;

        /// <summary>
        /// Routes the "B" button of the window's existing gamepad helper through
        /// <see cref="RequestClose"/>, avoiding a second polling loop on the same device.
        /// All other buttons keep the helper's default navigation behavior.
        /// </summary>
        public void AttachGamepadBack(GamepadDialogNavigationHelper helper, Action? backAction = null)
        {
            if (helper == null) throw new ArgumentNullException(nameof(helper));
            if (_gamepadHelper == helper) return;

            DetachGamepadBack();
            _gamepadHelper = helper;
            _previousNavigationHandler = helper.CustomNavigationHandler;
            var close = backAction ?? new Action(RequestClose);
            helper.CustomNavigationHandler = button =>
            {
                if (button == GamepadButton.B)
                {
                    close();
                    return true;
                }
                return _previousNavigationHandler?.Invoke(button) ?? false;
            };
        }

        private void DetachGamepadBack()
        {
            if (_gamepadHelper == null) return;
            _gamepadHelper.CustomNavigationHandler = _previousNavigationHandler;
            _gamepadHelper = null;
            _previousNavigationHandler = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            DetachGamepadBack();
            _chrome.CloseRequested -= OnCloseRequested;
            if (_dragHandle != null)
                _dragHandle.PointerPressed -= OnDragHandlePressed;
            // WindowDragHelper's handlers are detached with the control itself.
        }
    }
}
