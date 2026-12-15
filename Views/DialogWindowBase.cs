using Avalonia.Controls;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Views
{
    /// <summary>
    /// Common base for the application's modal dialogs. Centralizes the three pieces of plumbing
    /// that every dialog used to repeat in its constructor: dimming the owner while open,
    /// re-centering over the owner (X11's CenterOwner is unreliable for SizeToContent windows),
    /// and suspending the owner's gamepad input for the exact lifetime of the dialog.
    ///
    /// Call <see cref="InitializeDialogBehavior"/> once from the constructor, after
    /// InitializeComponent(). Placing the call after any Opened handler that changes the
    /// dialog's final size keeps centering correct (DialogCenterHelper re-centers on Opened).
    /// </summary>
    public abstract class DialogWindowBase : Window
    {
        private Window? _dialogOwner;
        private IGamepadInputHost? _suspendedHost;

        /// <summary>The owner used for dimming, centering and gamepad suspension.</summary>
        protected Window? DialogOwner => _dialogOwner ?? Owner as Window;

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

        /// <summary>Hides the owner's dim overlay synchronously, e.g. at the start of a fade-out.</summary>
        protected void HideOwnerDimNow() => DialogDimHelper.HideDimNow(this);
    }
}
