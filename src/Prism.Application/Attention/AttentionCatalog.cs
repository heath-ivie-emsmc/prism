namespace Prism.Application.Attention;

/// <summary>The row rule an Attention Check applies. The infrastructure maps each to a fixed SQL fragment; request text never reaches SQL.</summary>
public enum AttentionPredicate
{
    /// <summary>A denial code is present and money is still owed.</summary>
    Denied,

    /// <summary>Denied, on hold, or in collections.</summary>
    NeedsAttention,

    /// <summary>Every claim in the period.</summary>
    All,

    InNegotiationTrack,
}

/// <summary>What an Attention Check is scoped by.</summary>
public enum AttentionScope
{
    /// <summary>Claims by date of service in one month, on the latest transport load. The check is a tab on the review page and has a count.</summary>
    Period,

    /// <summary>
    /// Encounters on the newest AR days load, as of that load, with no month to choose: the warehouse keeps encounter-level AR detail for the current day only.
    /// The check is reached by a server-built link with its filters, is not a tab and has no count.
    /// </summary>
    NewestLoad,
}

/// <summary>One named rule over claim data that flags items needing customer action, and what it is scoped by.</summary>
public sealed record AttentionCheck(string Key, string Name, string Description, int Order, AttentionPredicate Predicate, AttentionScope Scope = AttentionScope.Period);

/// <summary>
/// The catalog of Attention Checks. Claim rows behind any of these need the claims permission and leave an audit record.
/// The tabs on the review page are the period checks (<see cref="PeriodChecks"/>), so a new period check is one entry here and one predicate in the infrastructure.
/// A newest-load check (<see cref="OpenNegotiations"/>) has its own route and filters.
/// </summary>
public static class AttentionCatalog
{
    /// <summary>The most claims one check, period and filter may match. Past this the read is refused, not truncated.</summary>
    public const int MaxClaims = 10_000;

    public const string Denied = "denied";
    public const string NeedsAttention = "needs_attention";
    public const string All = "all";
    public const string OpenNegotiations = "open_negotiations";

    public static IReadOnlyList<AttentionCheck> Checks { get; } =
    [
        new(Denied, "Denied", "Claims with a denial code and money still owed.", 1, AttentionPredicate.Denied),
        new(NeedsAttention, "Needs attention", "Denied claims, claims on hold, and claims in collections.", 2, AttentionPredicate.NeedsAttention),
        new(All, "All", "Every claim for the period.", 3, AttentionPredicate.All),
        new(OpenNegotiations, "IDR and open negotiations", "Claims in one configured negotiation group (a track or one step of a track) on the newest trip load.", 5, AttentionPredicate.InNegotiationTrack, AttentionScope.NewestLoad),
    ];

    /// <summary>The checks scoped by a month: the tabs on the review page and the checks the counts route counts.</summary>
    public static IReadOnlyList<AttentionCheck> PeriodChecks { get; } = [.. Checks.Where(check => check.Scope == AttentionScope.Period)];

    public static AttentionCheck? Find(string? key) =>
        key is null ? null : Checks.FirstOrDefault(check => string.Equals(check.Key, key, StringComparison.Ordinal));
}
