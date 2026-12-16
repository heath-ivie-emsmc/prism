using System.Security.Cryptography;
using System.Text;
using Prism.Application.Warehouse;

namespace Prism.Application.Metrics;

/// <summary>
/// One configured row of the open negotiations Metric: a whole track, or one step of a track. The name shown is the track name for a whole track and the step name
/// for a step, with its track in parentheses when the step name would repeat another row's name; names always come from configuration. Step is null for a whole track. The match names are what the warehouse text is compared with.
/// </summary>
public sealed record NegotiationGroup(string Key, string Name, string Track, string? Step)
{
    public const string StepKeySeparator = "--";

    public string TrackMatch => MatchNameFor(Track);

    public string StepMatch => Step is null ? string.Empty : MatchNameFor(Step);

    public bool IsWholeTrack => Step is null;

    public static NegotiationGroup From(string configuredEntry)
    {
        string[] parts = configuredEntry.Split(OpenNegotiationsOptions.StepSeparator, StringSplitOptions.TrimEntries);
        string track = parts[0];
        if (parts.Length == 1)
        {
            return new NegotiationGroup(KeyFor(track), track, track, null);
        }

        string step = parts[1];
        return new NegotiationGroup(KeyFor(track) + StepKeySeparator + KeyFor(step), step, track, step);
    }

    public static string KeyFor(string name)
    {
        var key = new StringBuilder(name.Length);
        foreach (char c in name.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                key.Append(c);
            }
            else if (key.Length > 0 && key[^1] != '-')
            {
                key.Append('-');
            }
        }

        return key.ToString().TrimEnd('-');
    }

    public static string MatchNameFor(string name)
    {
        var match = new StringBuilder(name.Length);
        bool pendingSpace = false;
        foreach (char c in name)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                pendingSpace = match.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                match.Append(' ');
                pendingSpace = false;
            }

            match.Append(c);
        }

        return match.ToString().ToLowerInvariant();
    }

    public string Canonical() => Step is null ? Track : $"{Track} {OpenNegotiationsOptions.StepSeparator} {Step}";
}

public sealed class OpenNegotiationsOptions
{
    public const string SectionName = "OpenNegotiations";

    public const char Separator = ';';

    public const char StepSeparator = '>';

    public const int MaxGroups = 50;

    public const int MaxNameLength = 32;

    public const int MaxKeyLength = (2 * MaxNameLength) + 2;

    public const int MaxGroupsLength = MaxGroups * ((2 * MaxNameLength) + 8);

    public string Groups { get; set; } = string.Empty;

    public IReadOnlyList<string> Entries() =>
        Groups.Length > MaxGroupsLength ? [] : Groups.Split(Separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public IReadOnlyList<NegotiationGroup> Configured() => Failures().Count > 0 ? [] : WithDistinctNames([.. Entries().Select(NegotiationGroup.From)]);

    public string GroupDigest() =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(Separator, Configured().Select(group => group.Canonical())))));

    public IReadOnlyList<string> Failures()
    {
        if (Groups.Length > MaxGroupsLength)
        {
            return [$"{SectionName}:Groups may be at most {MaxGroupsLength} characters long."];
        }

        IReadOnlyList<string> entries = Entries();
        if (entries.Count == 0)
        {
            return [$"{SectionName}:Groups must list at least one group, separated by '{Separator}'."];
        }

        if (entries.Count > MaxGroups)
        {
            return [$"{SectionName}:Groups may list at most {MaxGroups} groups."];
        }

        if (entries.Any(entry => !IsValidEntry(entry)))
        {
            return [$"Each {SectionName}:Groups entry must be a track or 'track {StepSeparator} step', each 1 to {MaxNameLength} printable ASCII characters with a letter or digit."];
        }

        List<NegotiationGroup> groups = [.. entries.Select(NegotiationGroup.From)];
        List<string> failures = [];
        if (groups.Select(group => group.Key).Distinct(StringComparer.Ordinal).Count() != groups.Count)
        {
            failures.Add($"{SectionName}:Groups entries must be unique, ignoring case, spacing and punctuation.");
        }

        if (HasOverlap(groups))
        {
            failures.Add($"{SectionName}:Groups may not list a whole track and a step of that same track.");
        }

        return failures;
    }

    // A step group is named by its step alone unless that name would repeat another row's: then it reads "Step (Track)", so no two rows or links share a name.
    private static List<NegotiationGroup> WithDistinctNames(List<NegotiationGroup> groups)
    {
        Dictionary<string, int> stepCounts = groups.Where(group => !group.IsWholeTrack).GroupBy(group => NegotiationGroup.KeyFor(group.Name), StringComparer.Ordinal).ToDictionary(names => names.Key, names => names.Count(), StringComparer.Ordinal);
        HashSet<string> wholeTrackNames = [.. groups.Where(group => group.IsWholeTrack).Select(group => NegotiationGroup.KeyFor(group.Name))];
        return [.. groups.Select(group => group.IsWholeTrack || (stepCounts[NegotiationGroup.KeyFor(group.Name)] == 1 && !wholeTrackNames.Contains(NegotiationGroup.KeyFor(group.Name)))
            ? group
            : group with { Name = $"{group.Step} ({group.Track})" })];
    }

    private static bool HasOverlap(IReadOnlyList<NegotiationGroup> groups)
    {
        HashSet<string> wholeTracks = [.. groups.Where(group => group.IsWholeTrack).Select(group => NegotiationGroup.KeyFor(group.Track))];
        return groups.Any(group => !group.IsWholeTrack && wholeTracks.Contains(NegotiationGroup.KeyFor(group.Track)));
    }

    private static bool IsValidEntry(string entry)
    {
        string[] parts = entry.Split(StepSeparator, StringSplitOptions.TrimEntries);
        return parts.Length <= 2 && parts.All(IsValidName);
    }

    private static bool IsValidName(string name) =>
        name.Length is >= 1 and <= MaxNameLength && name.All(character => character is >= ' ' and <= '~') && NegotiationGroup.KeyFor(name).Length > 0;
}

public sealed record OpenNegotiationsRow(NegotiationGroup Group, int Claims, decimal BalanceDue);

public sealed record OpenNegotiations(MetricDefinition Metric, ServiceLineFilter ServiceLine, IReadOnlyList<OpenNegotiationsRow> Rows)
{
    public int TotalClaims => Rows.Sum(row => row.Claims);

    public decimal TotalBalanceDue => Rows.Sum(row => row.BalanceDue);
}

public interface IOpenNegotiationsMetric
{
    public static MetricDefinition Definition { get; } = new(
        "open_negotiations",
        "IDR and open negotiations",
        "Claims in the configured negotiation groups (whole tracks or single steps of a track) on the newest load, with the count and the positive balance due per group.",
        "claims");

    Task<OpenNegotiations> GetOpenNegotiationsAsync(int providerId, ServiceLineFilter serviceLine, ReportingDivision? division, CancellationToken cancellationToken);
}
