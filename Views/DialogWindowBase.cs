using Avalonia;
using Avalonia.Controls;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Controls;

namespace OptiscalerClient.Views
{
    /// <summary>
    /// Common base for the application's modal dialogs. Centralizes the plumbing every dialog
    /// used to repeat: dimming the owner while open, re-centering over the owner (X11's CenterOwner
    /// is unreliable for SizeToContent windows), suspending the owner's gamepad input for the exact
    /// lifetime of the dialog, and the shared owned-dialog presentation lifecycle (fade-in,
    /// optional screen-fit, title-bar drag, gamepad helper creation/disposal).
    ///
    /// Call <see cref="InitializeDialogBehavior"/> once from the constructor, after
    /// InitializeComponent(). Placing the call after any Opened handler that changes the dialog's
    /// final size keeps centering correct (DialogCenterHelper re-centers on Opened).
    /// For owned dialog windows, also call <see cref="InitializeDialogPresentation"/> in the owner
    /// constructor; its Opened/Closed hooks run in registration order with the behavior handlers.
    /// </summary>
    public abstract class DialogWindowBase : Window
    {
        private Window? _dialogOwner;
        private IGamepadInputHost? _suspendedHost;
        private GamepadDialogNavigationHelper? _gamepadHelper;

        /// <summary>The owner used for dimming, centering and gamepad suspension.</summary>
        protected Window? DialogOwner => _dialogOwner ?? Owner as Window;

        /// <summary>The gamepad helper created for this dialog, if any.</summary>
        protected GamepadDialogNavigationHelper? DialogGamepadHelper => _gamepadHelper;

        /// <summary>The behavior attached to this dialog's <see cref="WindowChrome"/>, if any.</summary>
        protected WindowChromeBehavior? DialogChromeBehavior =>
            this.FindControl<WindowChrome>("Chrome")?.Behavior;

        protected void InitializeDialogBehavior(
            Window? owner = null,
            bool dimOwner = true,
            bool centerOnOwner = false,
            bool suspendOwnerGamepad = true)
        {
            _dialogOwner = owner ?? Owner as Window;

            if (dimOwner)
                DialogDimHelper.Register(this);

            if (centerOnOwner && _dialogOwner is Window centerTarget)
                DialogCenterHelper.Register(this, centerTarget);

            if (suspendOwnerGamepad && _dialogOwner is IGamepadInputHost host)
            {
                Opened += (_, _) =>
                {
                    // Deterministic suspension: two independent polling loops (owner + dialog)
                    // otherwise race on the same physical 'B' press and can close both windows.
                    _suspendedHost = host;
                    host.SuspendInput();
                };
                Closed += (_, _) =>
                {
                    if (_suspendedHost == null) return;
                    host.ResumeInput();
                    _suspendedHost = null;
                };
            }
        }

        /// <summary>
        /// Wires the shared lifecycle used by owned dialogs: starts invisible and fades in on
        /// open, optionally fits to the screen, drags via the title bar, creates the gamepad helper
        /// via <see cref="CreateDialogGamepadHelper"/> and disposes it on Closed, and optionally
        /// centers over <paramref name="centerOnOwner"/> after this dialog's own open-time sizing
        /// hook (<see cref="OnDialogOpened"/>) has run.
        /// </summary>
        protected void InitializeDialogPresentation(
            bool fitToScreen = false,
            Window? centerOnOwner = null)
        {
            Opacity = 0;

            if (fitToScreen)
                WindowScreenFitHelper.FitToScreen(this);

            DialogChromeHelper.AttachTitleBarDrag(this);

            Opened += (_, _) =>
            {
                OnDialogOpening();
                DialogChromeHelper.ApplyFadeIn(this);
                EnsureDialogGamepadHelper();
                OnDialogOpened();
            };

            Closed += (_, _) =>
            {
                OnDialogClosed();
                _gamepadHelper?.Dispose();
                _gamepadHelper = null;
            };

            // Registered last so this re-center handler runs after OnDialogOpened (height cap).
            if (centerOnOwner != null)
                DialogCenterHelper.Register(this, centerOnOwner);
        }

        /// <summary>Opens the gamepad helper on first Opened via the virtual factory.</summary>
        private void EnsureDialogGamepadHelper()
        {
            if (_gamepadHelper != null) return;
            _gamepadHelper = CreateDialogGamepadHelper();
            if (_gamepadHelper != null)
                OnDialogGamepadHelperCreated(_gamepadHelper);
        }

        /// <summary>Factory for the dialog's gamepad helper; defaults to finding MainScrollViewer.</summary>
        protected virtual GamepadDialogNavigationHelper? CreateDialogGamepadHelper() =>
            new(this, this.FindControl<ScrollViewer>("MainScrollViewer"));

        /// <summary>Runs before the fade-in on Opened (e.g. explicit activation).</summary>
        protected virtual void OnDialogOpening() { }

        /// <summary>Runs after the gamepad helper is created on Opened (e.g. seeding, back wiring).</summary>
        protected virtual void OnDialogGamepadHelperCreated(GamepadDialogNavigationHelper helper) { }

        /// <summary>Runs after helper creation on Opened (e.g. initial focus or height cap).</summary>
        protected virtual void OnDialogOpened() { }

        /// <summary>Runs on Closed before the helper is disposed (e.g. unsubscribing events).</summary>
        protected virtual void OnDialogClosed() { }

        /// <summary>Hides the owner's dim overlay synchronously, e.g. at the start of a fade-out.</summary>
        protected void HideOwnerDimNow() => DialogDimHelper.HideDimNow(this);
    }
}
