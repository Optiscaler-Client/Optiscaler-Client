using Xunit;

namespace OptiscalerClient.Tests.Common;

/// <summary>
/// Marks a test that should only run on Windows.
/// On other platforms the test is skipped automatically via xUnit's Skip mechanism.
///
/// NOTE: Because <c>AvaloniaFactAttribute</c> is sealed, these derive from plain
/// <c>FactAttribute</c>. Tests that need the Avalonia UI thread should call
/// <c>AvaloniaDispatcher.UIThread.InvokeAsync</c> manually, or simply not require
/// an active Avalonia dispatcher (most headless tests do not).
/// </summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
            Skip = "This test only runs on Windows.";
    }
}

/// <summary>
/// Marks a test that should only run on Linux.
/// On other platforms the test is skipped automatically via xUnit's Skip mechanism.
/// </summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
            Skip = "This test only runs on Linux.";
    }
}
