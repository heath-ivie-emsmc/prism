using Microsoft.Extensions.Options;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;

namespace Prism.Infrastructure.Metrics;

internal static class NegotiationSql
{
    internal const string TracksParameter = "tracks";

    internal const string MatchName =
        "lower(btrim(left(btrim(regexp_replace(left(COALESCE(track, ''), 2000), '[[:cntrl:][:space:]]+', ' ', 'g')), 120)))";

    internal const string InTrack = "(" + MatchName + " = ANY(@tracks))";
}

public sealed class OpenNegotiationsMetric(IWarehouse warehouse, IWarehouseProviderResolver providers, IOptions<OpenNegotiationsOptions> options) : IOpenNegotiationsMetric
{
    internal const string OpenNegotiationsSql =
        $"""
        SELECT {NegotiationSql.MatchName} AS track_name, COUNT(*) AS claims, COALESCE(SUM({ClaimAttentionSql.OwedBalance}), 0) AS balance_due
        FROM {ClaimAttentionSql.Table}
        WHERE {TripSql.LatestLoad}
          AND {TripSql.ServiceLine}
          AND {DivisionSql.Filter}
          AND {NegotiationSql.InTrack}
        GROUP BY track_name
        """;

    public async Task<OpenNegotiations> GetOpenNegotiationsAsync(int providerId, ServiceLineFilter serviceLine, ReportingDivision? division, CancellationToken cancellationToken)
    {
        IReadOnlyList<NegotiationTrack> tracks = options.Value.Configured();
        int warehouseId = await providers.ResolveAsync(providerId, cancellationToken);
        var query = new WarehouseQuery(
            OpenNegotiationsSql,
            new Dictionary<string, object?>
            {
                [WarehouseQuery.ProviderParameter] = warehouseId,
                ["include_air"] = serviceLine is ServiceLineFilter.Both or ServiceLineFilter.Air,
                ["include_ground"] = serviceLine is ServiceLineFilter.Both or ServiceLineFilter.Ground,
                [DivisionSql.Parameter] = division?.Name ?? string.Empty,
                [NegotiationSql.TracksParameter] = tracks.Select(track => track.MatchName).ToArray(),
            })
        { Name = "OpenNegotiationsMetric" };

        IReadOnlyList<Row> rows = await warehouse.QueryAsync(
            query,
            reader => new Row(reader.GetString(0), (int)reader.GetInt64(1), reader.GetDecimal(2)),
            cancellationToken);

        Dictionary<string, Row> byName = rows.ToDictionary(row => row.MatchName, StringComparer.Ordinal);
        List<OpenNegotiationsRow> result = [.. tracks
            .Where(track => byName.ContainsKey(track.MatchName))
            .Select(track => new OpenNegotiationsRow(track, byName[track.MatchName].Claims, byName[track.MatchName].BalanceDue))
            .OrderByDescending(row => row.Claims)
            .ThenBy(row => row.Track.Name, StringComparer.Ordinal)];

        return new OpenNegotiations(IOpenNegotiationsMetric.Definition, serviceLine, result);
    }

    private sealed record Row(string MatchName, int Claims, decimal BalanceDue);
}
