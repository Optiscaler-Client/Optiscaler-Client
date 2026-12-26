using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using System.Runtime.Versioning;

namespace OptiscalerClient.Services;

[SupportedOSPlatform("windows")]
public class WindowsGamepadDetectionService : IGamepadDetectionService
{
    public event EventHandler<GamepadEventArgs>? GamepadInputReceived;
    public event EventHandler<bool>? GamepadConnectionChanged;

    private CancellationTokenSource? _cts;
    private Task? _pollingTask;
    private ushort _lastButtons = 0;
    private bool _isConnected = false;

    // True once we've captured a real baseline reading. Until then, whatever
    // is already held is absorbed silently instead of firing a synthetic
    // "just pressed" event — otherwise a fresh service instance (one gets
    // created per window/dialog) treats a button still physically held from
    // the interaction that opened it (e.g. holding 'A' while a ConfirmDialog
    // appears) as a brand new press, auto-triggering whatever is focused.
    private bool _hasBaseline = false;

    // Thumbstick state tracking — one bool per direction, set when axis crosses deadzone
    private const short ThumbDeadzone = 10000;
    private bool _tlUp, _tlDown, _tlLeft, _tlRight;   // left stick
    private bool _trUp, _trDown, _trLeft, _trRight;   // right stick

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern int XInputGetState(int dwUserIndex, out XINPUT_STATE pState);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern int XInputGetStateFallback(int dwUserIndex, out XINPUT_STATE pState);

    private bool _useFallback = false;
    private readonly object _sync = new();

    public void StartListening()
    {
        lock (_sync)
        {
            if (_cts != null) return;
            var cts = new CancellationTokenSource();
            _cts = cts;
            _pollingTask = Task.Run(() => PollLoop(cts.Token), cts.Token);
        }
    }

    public void StopListening()
    {
        CancellationTokenSource? cts;
        Task? task;
        lock (_sync)
        {
            cts = _cts;
            task = _pollingTask;
            if (cts == null) return;
            _cts = null;
            _pollingTask = null;
        }

        try { cts.Cancel(); } catch { }

        // Don't block the UI thread joining the poll loop, and only dispose the CTS once the
        // loop has actually finished so it can't race a newly started loop on the old token.
        if (task == null || task.IsCompleted)
        {
            try { cts.Dispose(); } catch { }
        }
        else
        {
            SafeFireAndForget.Run(() => task.ContinueWith(t =>
            {
                try { cts.Dispose(); } catch { }
            }, TaskScheduler.Default), context: nameof(StopListening));
        }
    }

    private async Task PollLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            XINPUT_STATE state;
            int result = 1;

            try
            {
                if (!_useFallback)
                    result = XInputGetState(0, out state);
                else
                    result = XInputGetStateFallback(0, out state);
            }
            catch (DllNotFoundException)
            {
                if (!_useFallback)
                {
                    _useFallback = true;
                    continue;
                }
                // If no XInput, cancel silently
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }

            int pollDelay = 16;
            if (result == 0) // ERROR_SUCCESS
            {
                if (!_isConnected)
                {
                    _isConnected = true;
                    GamepadConnectionChanged?.Invoke(this, true);
                }

                ushort currentButtons = state.Gamepad.wButtons;

                if (!_hasBaseline)
                {
                    // First reading after StartListening()/reconnect: absorb
                    // whatever is currently held as the baseline, silently.
                    _lastButtons = currentButtons;
                    PrimeThumbSticks(state.Gamepad);
                    _hasBaseline = true;
                }
                else
                {
                    // Compare with last state
                    if (currentButtons != _lastButtons)
                    {
                        CheckButton(currentButtons, _lastButtons, 0x0001, GamepadButton.DPadUp);
                        CheckButton(currentButtons, _lastButtons, 0x0002, GamepadButton.DPadDown);
                        CheckButton(currentButtons, _lastButtons, 0x0004, GamepadButton.DPadLeft);
                        CheckButton(currentButtons, _lastButtons, 0x0008, GamepadButton.DPadRight);
                        CheckButton(currentButtons, _lastButtons, 0x0010, GamepadButton.Start);
                        CheckButton(currentButtons, _lastButtons, 0x0020, GamepadButton.Back);
                        CheckButton(currentButtons, _lastButtons, 0x0100, GamepadButton.L1);
                        CheckButton(currentButtons, _lastButtons, 0x0200, GamepadButton.R1);
                        CheckButton(currentButtons, _lastButtons, 0x1000, GamepadButton.A);
                        CheckButton(currentButtons, _lastButtons, 0x2000, GamepadButton.B);
                        CheckButton(currentButtons, _lastButtons, 0x4000, GamepadButton.X);
                        CheckButton(currentButtons, _lastButtons, 0x8000, GamepadButton.Y);

                        _lastButtons = currentButtons;
                    }

                    // Thumbstick axes are always checked (deadzone filtering inside)
                    CheckThumbSticks(state.Gamepad);
                }
            }
            else
            {
                // Back off while disconnected instead of busy-polling at 60fps.
                pollDelay = 500;
                if (_isConnected)
                {
                    _isConnected = false;
                    _hasBaseline = false; // re-prime on reconnect
                    GamepadConnectionChanged?.Invoke(this, false);
                }
            }

            try
            {
                await Task.Delay(pollDelay, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void CheckButton(ushort current, ushort last, ushort mask, GamepadButton button)
    {
        bool isCurrentlyPressed = (current & mask) == mask;
        bool wasPressed = (last & mask) == mask;

        if (isCurrentlyPressed && !wasPressed)
            GamepadInputReceived?.Invoke(this, new GamepadEventArgs { Button = button, IsPressed = true });
        else if (!isCurrentlyPressed && wasPressed)
            GamepadInputReceived?.Invoke(this, new GamepadEventArgs { Button = button, IsPressed = false });
    }

    // Sets the held-direction flags to match the current axis reading without
    // firing any events — used for the initial baseline (see _hasBaseline).
    private void PrimeThumbSticks(XINPUT_GAMEPAD gamepad)
    {
        _tlRight = gamepad.sThumbLX > ThumbDeadzone;
        _tlLeft = gamepad.sThumbLX < -ThumbDeadzone;
        _tlUp = gamepad.sThumbLY > ThumbDeadzone;
        _tlDown = gamepad.sThumbLY < -ThumbDeadzone;

        _trRight = gamepad.sThumbRX > ThumbDeadzone;
        _trLeft = gamepad.sThumbRX < -ThumbDeadzone;
        _trUp = gamepad.sThumbRY > ThumbDeadzone;
        _trDown = gamepad.sThumbRY < -ThumbDeadzone;
    }

    private void CheckThumbSticks(XINPUT_GAMEPAD gamepad)
    {
        // Left stick
        CheckThumbAxis(gamepad.sThumbLX, ref _tlRight, ref _tlLeft, GamepadButton.ThumbLeftRight, GamepadButton.ThumbLeftLeft);
        CheckThumbAxis(gamepad.sThumbLY, ref _tlUp, ref _tlDown, GamepadButton.ThumbLeftUp, GamepadButton.ThumbLeftDown);
        // Right stick
        CheckThumbAxis(gamepad.sThumbRX, ref _trRight, ref _trLeft, GamepadButton.ThumbRightRight, GamepadButton.ThumbRightLeft);
        CheckThumbAxis(gamepad.sThumbRY, ref _trUp, ref _trDown, GamepadButton.ThumbRightUp, GamepadButton.ThumbRightDown);
    }

    // Fires pressed/released events when an axis crosses (+/-) the deadzone.
    // XInput Y axes: positive = up, negative = down.
    private void CheckThumbAxis(short value,
        ref bool positiveActive, ref bool negativeActive,
        GamepadButton positiveBtn, GamepadButton negativeBtn)
    {
        bool pos = value > ThumbDeadzone;
        bool neg = value < -ThumbDeadzone;

        if (pos && !positiveActive)
        {
            positiveActive = true;
            GamepadInputReceived?.Invoke(this, new GamepadEventArgs { Button = positiveBtn, IsPressed = true });
        }
        else if (!pos && positiveActive)
        {
            positiveActive = false;
            GamepadInputReceived?.Invoke(this, new GamepadEventArgs { Button = positiveBtn, IsPressed = false });
        }

        if (neg && !negativeActive)
        {
            negativeActive = true;
            GamepadInputReceived?.Invoke(this, new GamepadEventArgs { Button = negativeBtn, IsPressed = true });
        }
        else if (!neg && negativeActive)
        {
            negativeActive = false;
            GamepadInputReceived?.Invoke(this, new GamepadEventArgs { Button = negativeBtn, IsPressed = false });
        }
    }
}
