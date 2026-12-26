using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

/// <summary>
/// Single async entry point for every platform scanner. A scanner only implements the
/// discovery step; cancellation checking and the thread-pool hop live here so no scanner
/// needs its own <see cref="Task.Run"/> wrapper.
/// </summary>
public abstract class GameScannerBase : IGameScanner
{
    public async Task<List<Game>> ScanAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var games = await Task.Run(() => ScanCore(cancellationToken), cancellationToken).ConfigureAwait(false);

        // Discovery can finish after cancellation was requested; don't hand back a stale batch.
        cancellationToken.ThrowIfCancellationRequested();
        return games;
    }

    /// <summary>Performs the platform-specific, synchronous discovery work.</summary>
    protected abstract List<Game> ScanCore(CancellationToken cancellationToken);

    /// <summary>
    /// Adds a discovered game only when it has a non-empty name and install path that still
    /// exists on disk. Scanners that read metadata from registries/manifests all share this
    /// final installed-check so they never emit stale entries.
    /// </summary>
    protected static bool TryAddInstalledGame(List<Game> games, Game? game)
    {
        if (game is null ||
            string.IsNullOrEmpty(game.Name) ||
            string.IsNullOrEmpty(game.InstallPath) ||
            !Directory.Exists(game.InstallPath))
        {
            return false;
        }

        games.Add(game);
        return true;
    }
}
