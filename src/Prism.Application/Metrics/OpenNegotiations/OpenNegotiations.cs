using System.Security.Cryptography;
using System.Text;
using Prism.Application.Warehouse;

namespace Prism.Application.Metrics;

public sealed record NegotiationTrack(string Key, string Name, string MatchName)
{
    public static NegotiationTrack From(string configuredName)
    {
        string name = configuredName.Trim();
        return new NegotiationTrack(KeyFor(name), name, MatchNameFor(name));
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
}

public sealed class OpenNegotiationsOptions
{
    public const string SectionName = "OpenNegotiations";

    public const char Separator = ';';

    public const int MaxTracks = 50;

    public const int MaxNameLength = 32;

    public const int MaxTracksLength = MaxTracks * (MaxNameLength + 1);

    public string Tracks { get; set; } = string.Empty;

    public IReadOnlyList<string> Names() =>
        Tracks.Length > MaxTracksLength ? [] : Tracks.Split(Separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public IReadOnlyList<NegotiationTrack> Configured() => [.. Names().Select(NegotiationTrack.From)];

    public string TrackDigest() =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(Separator, Configured().Select(track => track.Name)))));

    public IReadOnlyList<string> Failures()
    {
        if (Tracks.Length > MaxTracksLength)
        {
            return [$"{SectionName}:Tracks may be at most {MaxTracksLength} characters long."];
        }

        IReadOnlyList<string> names = Names();
        if (names.Count == 0)
        {
            return [$"{SectionName}:Tracks must list at least one track name, separated by '{Separator}'."];
        }

        List<string> failures = [];
        if (names.Count > MaxTracks)
        {
            failures.Add($"{SectionName}:Tracks may list at most {MaxTracks} track names.");
        }

        if (names.Any(name => !IsValidName(name)))
        {
            failures.Add($"Each {SectionName}:Tracks name must be 1 to {MaxNameLength} printable ASCII characters and contain a letter or digit.");
            return failures;
        }

        if (Configured().Select(track => track.Key).Distinct(StringComparer.Ordinal).Count() != names.Count)
        {
            failures.Add($"{SectionName}:Tracks names must be unique, ignoring case, spacing and punctuation.");
        }

        return failures;
    }

    private static bool IsValidName(string name) =>
        name.Length is >= 1 and <= MaxNameLength && name.All(character => character is >= ' ' and <= '~') && NegotiationTrack.KeyFor(name).Length > 0;
}

public sealed record OpenNegotiationsRow(NegotiationTrack Track, int Claims, decimal BalanceDue);

public sealed record OpenNegotiations(MetricDefinition Metric, ServiceLineFilter ServiceLine, IReadOnlyList<OpenNegotiationsRow> Rows)
{
    public int TotalClaims => Rows.Sum(row => row.Claims);

    public decimal TotalBalanceDue => Rows.Sum(row => row.BalanceDue);
}

public interface IOpenNegotiationsMetric
{
    public static MetricDefinition Definition { get; } = new(
        "open_negotiations",
        "Open negotiations",
        "Claims in the configured negotiation tracks on the newest load, with the count and the positive balance due per track.",
        "claims");

    Task<OpenNegotiations> GetOpenNegotiationsAsync(int providerId, ServiceLineFilter serviceLine, ReportingDivision? division, CancellationToken cancellationToken);
}
