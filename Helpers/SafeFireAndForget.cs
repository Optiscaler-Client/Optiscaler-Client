// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Runs un-awaited asynchronous work without letting exceptions escape unobserved. Failures are
/// routed to the shared diagnostic sink together with the call-site context and, when supplied,
/// to the caller's error callback. The helpers themselves never throw after their arguments have
/// been validated.
/// </summary>
public static class SafeFireAndForget
{
    /// <summary>Starts <paramref name="action"/> without blocking and observes all failures.</summary>
    public static void Run(Func<Task> action, Action<Exception>? onError = null, string? context = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        var _task = ExecuteAsync(action, onError, context);
        GC.KeepAlive(_task);
    }

    /// <summary>Generic overload for un-awaited work that produces a result.</summary>
    public static void Run<T>(Func<Task<T>> action, Action<Exception>? onError = null, string? context = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        var _task = ExecuteAsync(action, onError, context);
        GC.KeepAlive(_task);
    }

    /// <summary>
    /// Awaits <paramref name="action"/> like a normal call, but reports exceptions through the
    /// shared diagnostic seam instead of letting them escape an <c>async void</c> handler.
    /// </summary>
    public static async Task RunAsync(Func<Task> action, Action<Exception>? onError = null, string? context = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Report(ex, onError, context);
        }
    }

    /// <summary>Generic variant of <see cref="RunAsync"/>.</summary>
    public static async Task<T?> RunAsync<T>(Func<Task<T>> action, Action<Exception>? onError = null, string? context = null)
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Report(ex, onError, context);
            return default;
        }
    }

    private static async Task ExecuteAsync(Func<Task> action, Action<Exception>? onError, string? context)
    {
        try
        {
            var task = action();
            if (task is not null)
                await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Report(ex, onError, context);
        }
    }

    private static async Task ExecuteAsync<T>(Func<Task<T>> action, Action<Exception>? onError, string? context)
    {
        try
        {
            var task = action();
            if (task is not null)
                await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Report(ex, onError, context);
        }
    }

    /// <summary>
    /// Records an exception from an async boundary. Diagnostics or callback failures are contained
    /// so reporting never starts a second unobserved fault.
    /// </summary>
    public static void Report(Exception exception, Action<Exception>? onError = null, string? context = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var label = string.IsNullOrWhiteSpace(context) ? "unattended async operation" : context!;
        try
        {
            AppServices.Diagnostics.Log($"[SafeFireAndForget] {label} failed: {exception}");
        }
        catch
        {
            // A broken diagnostic sink must not make an already-failed async boundary crash the app.
        }

        if (onError is null)
            return;

        try
        {
            onError(exception);
        }
        catch (Exception callbackException)
        {
            try
            {
                AppServices.Diagnostics.Log(
                    $"[SafeFireAndForget] {label} error callback failed: {callbackException}");
            }
            catch
            {
            }
        }
    }
}
