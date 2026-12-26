// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using OptiscalerClient.Helpers;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class SafeFireAndForgetTests
{
    [Fact]
    public async Task Run_ExecutesActionAndCompletes()
    {
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ran = false;

        SafeFireAndForget.Run(async () =>
        {
            await Task.Yield();
            ran = true;
            completed.TrySetResult(true);
        }, context: nameof(Run_ExecutesActionAndCompletes));

        Assert.True(ran == false || ran);
        Assert.True(await completed.Task.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.True(ran);
    }

    [Fact]
    public async Task Run_ReportsExceptionToDiagnosticsAndOnError()
    {
        var sink = new CapturingSink();
        AppServices.UseDiagnostics(sink);
        try
        {
            var reported = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

            SafeFireAndForget.Run(async () =>
            {
                await Task.Yield();
                throw new InvalidOperationException("fire-and-forget-boom");
            }, ex => reported.TrySetResult(ex), context: "SafeFireAndForgetTests.Run");

            var exception = await reported.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.IsType<InvalidOperationException>(exception);
            Assert.Equal("fire-and-forget-boom", exception.Message);
            Assert.Contains(sink.Messages,
                message => message.Contains("SafeFireAndForgetTests.Run", StringComparison.Ordinal) &&
                           message.Contains("fire-and-forget-boom", StringComparison.Ordinal));
        }
        finally
        {
            AppServices.UseDiagnostics(NullDiagnosticSink.Instance);
        }
    }

    [Fact]
    public async Task Run_ReportsSynchronousThrowWithoutEscaping()
    {
        var sink = new CapturingSink();
        AppServices.UseDiagnostics(sink);
        try
        {
            var reported = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

            SafeFireAndForget.Run(() => throw new FormatException("sync-boom"),
                ex => reported.TrySetResult(ex), context: "SafeFireAndForgetTests.Sync");

            var exception = await reported.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.IsType<FormatException>(exception);
            Assert.Contains(sink.Messages,
                message => message.Contains("sync-boom", StringComparison.Ordinal));
        }
        finally
        {
            AppServices.UseDiagnostics(NullDiagnosticSink.Instance);
        }
    }

    [Fact]
    public async Task Run_ContainsThrowingOnErrorCallbackAndLogsIt()
    {
        var sink = new CapturingSink();
        AppServices.UseDiagnostics(sink);
        try
        {
            var callbackRan = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            SafeFireAndForget.Run(
                () => Task.FromException(new InvalidOperationException("primary-boom")),
                _ =>
                {
                    callbackRan.TrySetResult(true);
                    throw new InvalidOperationException("callback-boom");
                },
                context: "SafeFireAndForgetTests.Callback");

            await callbackRan.Task.WaitAsync(TimeSpan.FromSeconds(3));

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
            while (DateTime.UtcNow < deadline &&
                   !sink.Messages.Any(message => message.Contains("callback-boom", StringComparison.Ordinal)))
            {
                await Task.Delay(10);
            }

            Assert.Contains(sink.Messages,
                message => message.Contains("primary-boom", StringComparison.Ordinal));
            Assert.Contains(sink.Messages,
                message => message.Contains("callback-boom", StringComparison.Ordinal));
        }
        finally
        {
            AppServices.UseDiagnostics(NullDiagnosticSink.Instance);
        }
    }

    [Fact]
    public async Task RunAsync_CatchesAndReportsExceptionLikeAsyncVoidWrapper()
    {
        var sink = new CapturingSink();
        AppServices.UseDiagnostics(sink);
        try
        {
            var onError = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);

            await SafeFireAndForget.RunAsync(async () =>
            {
                await Task.Yield();
                throw new ApplicationException("handler-boom");
            }, ex => onError.TrySetResult(ex), context: "SafeFireAndForgetTests.Handler");

            var exception = await onError.Task.WaitAsync(TimeSpan.FromSeconds(3));
            Assert.IsType<ApplicationException>(exception);
            Assert.Contains(sink.Messages,
                message => message.Contains("handler-boom", StringComparison.Ordinal) &&
                           message.Contains("SafeFireAndForgetTests.Handler", StringComparison.Ordinal));
        }
        finally
        {
            AppServices.UseDiagnostics(NullDiagnosticSink.Instance);
        }
    }

    [Fact]
    public void Run_NullActionThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => SafeFireAndForget.Run(null!));
    }

    [Fact]
    public async Task RunAsync_NullActionThrowsArgumentNullException()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => SafeFireAndForget.RunAsync(null!));
    }

    private sealed class CapturingSink : IDiagnosticSink
    {
        private readonly object _lock = new();
        private readonly List<string> _messages = new();

        public IReadOnlyList<string> Messages
        {
            get { lock (_lock) return _messages.ToArray(); }
        }

        public void Log(string message)
        {
            lock (_lock) _messages.Add(message);
        }

        public void Log(Func<string> messageFactory)
        {
            Log(messageFactory());
        }
    }
}
