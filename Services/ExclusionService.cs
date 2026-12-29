using OptiscalerClient.Models;
using System.Text.RegularExpressions;

namespace OptiscalerClient.Services;

/// <summary>
/// Loads the scan exclusion list from config.json and exposes
/// a fast IsExcluded(Game) check used by the scanner.
///
/// Matching rules (OR logic — either condition is enough to exclude):
///   1. Game.Name  == exclusion.Name         (case-insensitive, exact)
///   2. Game.InstallPath contains exclusion.PathSegment  (case-insensitive)
///
/// Empty Name or empty PathSegment means that field is not used for matching.
/// </summary>
public class ExclusionService
{
    private readonly List<ScanExclusion> _exclusions;
    private List<Regex?> _regexes = new();

    public ExclusionService(string configPath) : this(new ConfigStore(configPath))
    {
    }

    /// <summary>Uses the shared config store so exclusion rules have one loader.</summary>
    public ExclusionService(IConfigStore configStore)
    {
        _exclusions = configStore.LoadExclusions().ToList();
        _regexes = _exclusions.Select(rule => CompileRegex(rule.PathRegex)).ToList();
    }

    /// <summary>Uses an already-loaded rule list, such as the embedded config.json template.</summary>
    public ExclusionService(IReadOnlyList<ScanExclusion> exclusions)
    {
        ArgumentNullException.ThrowIfNull(exclusions);
        _exclusions = exclusions.ToList();
        _regexes = _exclusions.Select(rule => CompileRegex(rule.PathRegex)).ToList();
    }

    /// <summary>Returns true if the game should be skipped during scanning.</summary>
    public bool IsExcluded(Game game)
    {
        for (var i = 0; i < _exclusions.Count; i++)
        {
            var rule = _exclusions[i];

            // Match by name
            if (!string.IsNullOrWhiteSpace(rule.Name) &&
                game.Name.Equals(rule.Name, StringComparison.OrdinalIgnoreCase))
                return true;

            // Match by path segment (contains, case-insensitive)
            if (!string.IsNullOrWhiteSpace(rule.PathSegment) &&
                game.InstallPath.Contains(rule.PathSegment, StringComparison.OrdinalIgnoreCase))
                return true;

            // Match by regex pattern (case-insensitive, optional), using the
            // compiled regex stored for this rule.
            var regex = _regexes[i];
            if (regex != null && regex.IsMatch(game.InstallPath))
                return true;
        }
        return false;
    }

    /// <summary>All loaded exclusion rules — exposed so UI can display them.</summary>
    public IReadOnlyList<ScanExclusion> Exclusions => _exclusions;

    private static Regex? CompileRegex(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return null;
        try
        {
            return new Regex(pattern, RegexOptions.Compiled | RegexOptions.IgnoreCase);
        }
        catch (ArgumentException ex)
        {
            // An invalid pattern must be skipped rather than kept: IsExcluded would otherwise
            // throw on every game and abort the whole scan.
            ServiceLog.Log($"[ExclusionService] Invalid PathRegex '{pattern}': {ex.Message}");
            return null;
        }
    }

}
