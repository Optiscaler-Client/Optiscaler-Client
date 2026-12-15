using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class GameNameMatcherTests
{
    [Fact]
    public void Thresholds_MatchTheValuesTunedAgainstRealMismatches()
    {
        Assert.Equal(0.7, GameNameMatcher.DefaultMinScore);
        Assert.Equal(0.15, GameNameMatcher.DefaultMinMargin);
    }

    [Theory]
    [InlineData("Ragnarök", "ragnarok")]
    [InlineData("SpiderMan", "spider man")]
    [InlineData("Halo5Guardians", "halo5 guardians")]
    [InlineData("NBA", "nba")]
    [InlineData("Ragnarøk", "ragnarøk")]
    [InlineData("Marvel’s Spider‐Man 2", "marvels spider man 2")]
    [InlineData("Marvel`s Spider–Man 2", "marvels spider man 2")]
    [InlineData("Marvel‘s Spider-Man 2", "marvels spider man 2")]
    [InlineData("Spider‑Man", "spider man")]
    [InlineData("Hogwarts´ Legacy", "hogwarts legacy")]
    [InlineData("Hogwarts Legacy™", "hogwarts legacy")]
    [InlineData("Game® ©Title", "game title")]
    [InlineData("  The   Witcher 3  ", "the witcher 3")]
    public void Normalize_FoldsSuperficialTitleVariations(string input, string expected)
        => Assert.Equal(expected, GameNameMatcher.Normalize(input));

    [Theory]
    [InlineData("Silent Hill 2 Remake", new[] { "silent", "hill", "2" })]
    [InlineData("Halo 5 GOTY Edition", new[] { "halo", "5" })]
    [InlineData("Halo 5 definitive edition", new[] { "halo", "5" })]
    [InlineData("Halo 5 Remastered", new[] { "halo", "5" })]
    [InlineData("Resident Evil 9 Requiem Deluxe Edition", new[] { "resident", "evil", "9", "requiem" })]
    [InlineData("The Witcher 3", new[] { "witcher", "3" })]
    [InlineData("Game Demo", new[] { "game", "demo" })]
    [InlineData("Marvel's Spider-Man 2", new[] { "marvels", "spider", "man", "2" })]
    [InlineData("Ragnarök", new[] { "ragnarok" })]
    public void Tokenize_StripsEditionSuffixesAndStopWords(string input, string[] expected)
        => Assert.Equal(new HashSet<string>(expected), GameNameMatcher.Tokenize(input));

    [Fact]
    public void Tokenize_OfOnlyStopWordsReturnsEmptySet()
        => Assert.Empty(GameNameMatcher.Tokenize("The A An Of And"));

    [Fact]
    public void JaccardSimilarity_HandlesIdenticalDisjointAndPartialSets()
    {
        var a = new HashSet<string> { "a", "b" };
        var b = new HashSet<string> { "b", "c" };

        Assert.Equal(1.0, GameNameMatcher.JaccardSimilarity(a, a));
        Assert.Equal(0.0, GameNameMatcher.JaccardSimilarity(a, new HashSet<string> { "x", "y" }));
        Assert.Equal(0.0, GameNameMatcher.JaccardSimilarity(a, new HashSet<string>()));
        Assert.Equal(0.0, GameNameMatcher.JaccardSimilarity(new HashSet<string>(), new HashSet<string>()));
        Assert.Equal(1.0 / 3, GameNameMatcher.JaccardSimilarity(a, b));
    }

    [Fact]
    public void TryFuzzyMatch_AcceptsExtraNumberInOtherwiseSameTitle()
    {
        var candidates = new List<(string Item, HashSet<string> Tokens)>
        {
            ("Resident Evil Requiem", GameNameMatcher.Tokenize("Resident Evil Requiem"))
        };

        Assert.True(GameNameMatcher.TryFuzzyMatch("Resident Evil 9 Requiem", candidates, out var match));
        Assert.Equal("Resident Evil Requiem", match);
    }

    [Fact]
    public void TryFuzzyMatch_AcceptsNonContainmentPairAtExactlyTheScoreThreshold()
    {
        // Six of seven tokens shared: 0.75 >= 0.7, but there is no full containment.
        var candidates = new List<(string Item, HashSet<string> Tokens)>
        {
            ("Alpha Beta Gamma Delta Epsilon Zeta Theta",
                GameNameMatcher.Tokenize("Alpha Beta Gamma Delta Epsilon Zeta Theta"))
        };

        Assert.True(GameNameMatcher.TryFuzzyMatch("Alpha Beta Gamma Delta Epsilon Zeta Eta", candidates, out var match));
        Assert.Equal("Alpha Beta Gamma Delta Epsilon Zeta Theta", match);

        // Four of five tokens shared: 0.667 < 0.7 and no containment, so it must be rejected.
        Assert.False(GameNameMatcher.TryFuzzyMatch("Alpha Beta Gamma Delta Epsilon",
            new List<(string Item, HashSet<string> Tokens)>
            {
                ("Alpha Beta Gamma Delta Zeta", GameNameMatcher.Tokenize("Alpha Beta Gamma Delta Zeta"))
            }, out _));
    }

    [Fact]
    public void TryFuzzyMatch_RejectsGtaVAgainstGtaIVAtDefaultThreshold()
    {
        var candidates = new List<(string Item, HashSet<string> Tokens)>
        {
            ("Grand Theft Auto IV", GameNameMatcher.Tokenize("Grand Theft Auto IV"))
        };

        Assert.False(GameNameMatcher.TryFuzzyMatch("Grand Theft Auto V", candidates, out var match));
        Assert.Null(match);

        // 0.6 is exactly at the lowered threshold.
        Assert.True(GameNameMatcher.TryFuzzyMatch("Grand Theft Auto V", candidates, out match, minScore: 0.6));
        Assert.Equal("Grand Theft Auto IV", match);
    }

    [Fact]
    public void TryFuzzyMatch_HonorsExplicitMarginOverride()
    {
        var candidates = new List<(string Item, HashSet<string> Tokens)>
        {
            ("Alpha Beta Gamma Delta Epsilon", GameNameMatcher.Tokenize("Alpha Beta Gamma Delta Epsilon")),
            ("Alpha Beta Gamma Delta Zeta Eta", GameNameMatcher.Tokenize("Alpha Beta Gamma Delta Zeta Eta"))
        };

        // Scores 0.8 and ~0.67 (lead ~0.13): rejected at the default 0.15, accepted at 0.1.
        Assert.False(GameNameMatcher.TryFuzzyMatch("Alpha Beta Gamma Delta", candidates, out var match));
        Assert.Null(match);
        Assert.True(GameNameMatcher.TryFuzzyMatch("Alpha Beta Gamma Delta", candidates, out match, minMargin: 0.1));
        Assert.Equal("Alpha Beta Gamma Delta Epsilon", match);
    }

    [Fact]
    public void TryFuzzyMatch_RejectsAmbiguousLeadOverRunnerUp()
    {
        var candidates = new List<(string Item, HashSet<string> Tokens)>
        {
            ("Alpha Beta Gamma Delta Epsilon", GameNameMatcher.Tokenize("Alpha Beta Gamma Delta Epsilon")),
            ("Alpha Beta Gamma Delta Zeta Eta", GameNameMatcher.Tokenize("Alpha Beta Gamma Delta Zeta Eta"))
        };

        // Scores 0.8 and ~0.67: the lead is ~0.13, below the default 0.15 margin.
        Assert.False(GameNameMatcher.TryFuzzyMatch("Alpha Beta Gamma Delta", candidates, out var match));
        Assert.Null(match);
    }

    [Fact]
    public void TryFuzzyMatch_AcceptsSubtitleContainmentBelowScoreThreshold()
    {
        var candidates = new List<(string Item, HashSet<string> Tokens)>
        {
            ("Death Stranding 2", GameNameMatcher.Tokenize("Death Stranding 2"))
        };

        // Jaccard is 0.6, but every token of the shorter candidate is present (>= 2 shared tokens).
        Assert.True(GameNameMatcher.TryFuzzyMatch("Death Stranding 2: On The Beach", candidates, out var match));
        Assert.Equal("Death Stranding 2", match);

        // The inverse direction (short query, long candidate) must work via Math.Min too.
        Assert.True(GameNameMatcher.TryFuzzyMatch("Death Stranding 2",
            new List<(string Item, HashSet<string> Tokens)>
            {
                ("Death Stranding 2: On The Beach", GameNameMatcher.Tokenize("Death Stranding 2: On The Beach"))
            }, out var inverseMatch));
        Assert.Equal("Death Stranding 2: On The Beach", inverseMatch);
    }

    [Fact]
    public void TryFuzzyMatch_StillRequiresMarginWhenContainmentApplies()
    {
        var candidates = new List<(string Item, HashSet<string> Tokens)>
        {
            ("Death Stranding 2: On The Beach", GameNameMatcher.Tokenize("Death Stranding 2: On The Beach")),
            ("Death Stranding 2: On The Beach Again", GameNameMatcher.Tokenize("Death Stranding 2: On The Beach Again"))
        };

        // Both candidates contain the query (0.6 vs 0.5), but the 0.1 lead is below the 0.15 margin.
        Assert.False(GameNameMatcher.TryFuzzyMatch("Death Stranding 2", candidates, out var match));
        Assert.Null(match);
    }

    [Fact]
    public void TryFuzzyMatch_RejectsEmptyCandidateListAndZeroTokenCandidates()
    {
        Assert.False(GameNameMatcher.TryFuzzyMatch("Cyberpunk 2077",
            new List<(string Item, HashSet<string> Tokens)>(), out _));
        Assert.False(GameNameMatcher.TryFuzzyMatch("Cyberpunk 2077",
            new List<(string Item, HashSet<string> Tokens)>
            {
                ("The A An Of And", GameNameMatcher.Tokenize("The A An Of And"))
            }, out _));
    }

    [Fact]
    public void TryFuzzyMatch_RejectsSingleTokenOverlap()
    {
        var candidates = new List<(string Item, HashSet<string> Tokens)>
        {
            ("Cyberpunk 2077 Phantom Liberty", GameNameMatcher.Tokenize("Cyberpunk 2077 Phantom Liberty"))
        };

        Assert.False(GameNameMatcher.TryFuzzyMatch("Cyberpunk", candidates, out var match));
        Assert.Null(match);
    }

    [Fact]
    public void TryFuzzyMatch_RejectsEmptyQuery()
        => Assert.False(GameNameMatcher.TryFuzzyMatch(
            "",
            new List<(string Item, HashSet<string> Tokens)>
            {
                ("Cyberpunk 2077", GameNameMatcher.Tokenize("Cyberpunk 2077"))
            },
            out _));
}
