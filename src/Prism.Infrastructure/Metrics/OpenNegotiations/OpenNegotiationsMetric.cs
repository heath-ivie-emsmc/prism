using Microsoft.Extensions.Options;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;

namespace Prism.Infrastructure.Metrics;

/// <summary>
/// The one way a claim is put in a configured negotiation group, shared by the Metric and its claim list so their counts agree. <see cref="ScopedClaims"/> reads the
/// newest load for the Service Line and division, keeps only claims whose cleaned track is a configured group's track, and cleans their track and step once per
/// row (materialized, so the cleaning never runs per group); <see cref="GroupJoin"/> then matches the cleaned names with the groups, which arrive as two parallel
/// arrays (an empty step means the whole track). The CTE carries only the encounter key, the owed balance and the two match columns.
/// </summary>
internal static class NegotiationSql
{
    internal const string TracksParameter = "group_tracks";

    internal const string StepsParameter = "group_steps";

    internal const string TrackMatch = "lower(btrim(left(btrim(regexp_replace(left(COALESCE(track, ''), 2000), '[[:cntrl:][:space:]]+', ' ', 'g')), 120)))";

    internal const string StepMatch = "lower(btrim(left(btrim(regexp_replace(left(COALESCE(step, ''), 2000), '[[:cntrl:][:space:]]+', ' ', 'g')), 120)))";

    internal const string Scope = TripSql.LatestLoad + " AND " + TripSql.ServiceLine + " AND " + DivisionSql.Filter;

    internal const string GroupJoin =
        "JOIN unnest(CAST(@group_tracks AS text[]), CAST(@group_steps AS text[])) WITH ORDINALITY AS negotiation_group(group_track, group_step, group_position)"
        + " ON (negotiation_group.group_track = negotiation_claim.claim_track AND (negotiation_group.group_step = '' OR negotiation_group.group_step = negotiation_claim.claim_step))";

    internal const string GroupTrackPrefilter = TrackMatch + " = ANY(CAST(@group_tracks AS text[]))";

    internal const string ScopedClaims =
        "negotiation_claim AS MATERIALIZED (SELECT encounter_id, " + ClaimAttentionSql.OwedBalance + " AS owed, " + TrackMatch + " AS claim_track, " + StepMatch + " AS claim_step"
        + " FROM " + ClaimAttentionSql.Table + " WHERE " + Scope + " AND " + GroupTrackPrefilter + ")";

    internal static void AddGroups(Dictionary<string, object?> parameters, IReadOnlyList<NegotiationGroup> groups)
    {
        parameters[TracksParameter] = groups.Select(group => group.TrackMatch).ToArray();
        parameters[StepsParameter] = groups.Select(group => group.StepMatch).ToArray();
    }
}

public sealed class OpenNegotiationsMetric(IWarehouse warehouse, IWarehouseProviderResolver providers, IOptions<OpenNegotiationsOptions> options) : IOpenNegotiationsMetric
{
    internal static readonly string OpenNegotiationsSql =
        $"""
        WITH {NegotiationSql.ScopedClaims}
        SELECT negotiation_group.group_position, COUNT(*) AS claims, COALESCE(SUM(negotiation_claim.owed), 0) AS balance_due
        FROM negotiation_claim
        {NegotiationSql.GroupJoin}
        GROUP BY negotiation_group.group_position
        """;

    public async Task<OpenNegotiations> GetOpenNegotiationsAsync(int providerId, ServiceLineFilter serviceLine, ReportingDivision? division, CancellationToken cancellationToken)
    {
        IReadOnlyList<NegotiationGroup> groups = options.Value.Configured();
        int warehouseId = await providers.ResolveAsync(providerId, cancellationToken);
        var parameters = new Dictionary<string, object?>
        {
            [WarehouseQuery.ProviderParameter] = warehouseId,
            ["include_air"] = serviceLine is ServiceLineFilter.Both or ServiceLineFilter.Air,
            ["include_ground"] = serviceLine is ServiceLineFilter.Both or ServiceLineFilter.Ground,
            [DivisionSql.Parameter] = division?.Name ?? string.Empty,
        };
        NegotiationSql.AddGroups(parameters, groups);

        IReadOnlyList<Row> rows = await warehouse.QueryAsync(
            new WarehouseQuery(OpenNegotiationsSql, parameters) { Name = "OpenNegotiationsMetric" },
            reader => new Row(reader.GetInt64(0), (int)reader.GetInt64(1), reader.GetDecimal(2)),
            cancellationToken);

        List<OpenNegotiationsRow> result = [.. rows
            .Where(row => row.Position >= 1 && row.Position <= groups.Count)
            .Select(row => new OpenNegotiationsRow(groups[(int)row.Position - 1], row.Claims, row.BalanceDue))
            .OrderByDescending(row => row.Claims)
            .ThenBy(row => row.Group.Name, StringComparer.Ordinal)
            .ThenBy(row => row.Group.Key, StringComparer.Ordinal)];

        return new OpenNegotiations(IOpenNegotiationsMetric.Definition, serviceLine, result);
    }

    private sealed record Row(long Position, int Claims, decimal BalanceDue);
}
