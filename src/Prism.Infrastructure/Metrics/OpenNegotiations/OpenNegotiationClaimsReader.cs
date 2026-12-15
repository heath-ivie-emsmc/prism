using System.Data.Common;
using Microsoft.Extensions.Options;
using Prism.Application.Attention;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;

namespace Prism.Infrastructure.Metrics;

public sealed class OpenNegotiationClaimsReader(IWarehouse warehouse, IWarehouseProviderResolver providers, IOptions<OpenNegotiationsOptions> options) : IOpenNegotiationClaims
{
    internal const int MaxTextLength = 120;

    internal static readonly string ClaimsSql =
        $"""
        WITH {NegotiationSql.ScopedClaims},
        matched AS (
            SELECT negotiation_claim.encounter_id, negotiation_claim.owed
            FROM negotiation_claim
            {NegotiationSql.GroupJoin}
        ),
        summed AS (
            SELECT COUNT(*) AS total, COALESCE(SUM(owed), 0) AS balance FROM matched
        ),
        flagged AS (
            SELECT {ClaimColumns()}
            FROM matched
            JOIN {ClaimAttentionSql.Table} AS claim_source ON claim_source.encounter_id = matched.encounter_id AND {NegotiationSql.Scope}
        ),
        paged AS (
            SELECT encounter_id, claim_ref, service_date, payer, payer_category, division, step, last_action_date, balance_due
            FROM flagged
            ORDER BY balance_due DESC, claim_ref, encounter_id
            LIMIT CAST(@page_size AS bigint) OFFSET CAST(@page_offset AS bigint)
        )
        SELECT (SELECT MAX(snapshot_date) FROM {ClaimAttentionSql.Table} WHERE provider_id = @provider_id) AS load_date,
               summed.total, summed.balance,
               paged.encounter_id, paged.claim_ref, paged.service_date, paged.payer, paged.payer_category, paged.division, paged.step,
               paged.last_action_date, paged.balance_due
        FROM summed
        LEFT JOIN paged ON TRUE
        ORDER BY paged.balance_due DESC NULLS FIRST, paged.claim_ref, paged.encounter_id
        """;

    public Task<NegotiationClaims> GetClaimsAsync(int providerId, NegotiationClaimsFilter filter, AttentionPage? page, CancellationToken cancellationToken)
    {
        if (!options.Value.Configured().Contains(filter.Group))
        {
            throw new ArgumentOutOfRangeException(nameof(filter), "The group is not a configured negotiation group.");
        }

        return RunAsync(providerId, filter, page, cancellationToken);
    }

    private async Task<NegotiationClaims> RunAsync(int providerId, NegotiationClaimsFilter filter, AttentionPage? page, CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, object?>
        {
            [WarehouseQuery.ProviderParameter] = await providers.ResolveAsync(providerId, cancellationToken),
            ["include_air"] = filter.ServiceLine is ServiceLineFilter.Both or ServiceLineFilter.Air,
            ["include_ground"] = filter.ServiceLine is ServiceLineFilter.Both or ServiceLineFilter.Ground,
            [DivisionSql.Parameter] = filter.Division?.Name ?? string.Empty,
            ["page_size"] = page?.Size,
            ["page_offset"] = page is null ? 0 : (page.Number - 1) * page.Size,
        };
        NegotiationSql.AddGroups(parameters, [filter.Group]);

        IReadOnlyList<Row> rows = await warehouse.QueryAsync(new WarehouseQuery(ClaimsSql, parameters) { Name = "OpenNegotiationClaims" }, ReadRow, cancellationToken);
        if (rows.Count == 0)
        {
            return new NegotiationClaims(null, [], 0, 0m);
        }

        Row first = rows[0];
        if (first.Total > AttentionCatalog.MaxClaims)
        {
            throw new WarehouseResultTooLargeException(AttentionCatalog.MaxClaims);
        }

        NegotiationClaim[] claims = [.. rows.Where(r => r.Claim is not null).Select(r => r.Claim!)];
        return new NegotiationClaims(first.LoadDate, claims, (int)first.Total, first.Balance);
    }

    private static string ClaimColumns() =>
        $"""
        matched.encounter_id,
                       COALESCE(NULLIF(trim(run_number), ''), claim_source.encounter_id::text) AS claim_ref,
                       dos::date AS service_date,
                       {Clean("prim_pay", "Not recorded")} AS payer,
                       {CleanOrNull("prim_pay_category")} AS payer_category,
                       {Clean(DivisionSql.NormalizedName, "Not recorded")} AS division,
                       {Clean("step", "Not recorded")} AS step,
                       last_event_date::date AS last_action_date,
                       COALESCE(balance_due, 0) AS balance_due
        """;

    private static string CleanOrNull(string column) =>
        $"NULLIF(btrim(left(btrim(regexp_replace(left({column}, 2000), '[[:cntrl:][:space:]]+', ' ', 'g')), {MaxTextLength})), '')";

    private static string Clean(string column, string fallback) => $"COALESCE({CleanOrNull(column)}, '{fallback}')";

    private static DateOnly? DateOrNull(DbDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : DateOnly.FromDateTime(reader.GetDateTime(ordinal));

    private static NegotiationClaim? ReadClaim(DbDataReader reader)
    {
        if (reader.IsDBNull(3))
        {
            return null;
        }

        return new NegotiationClaim(
            reader.GetInt64(3),
            reader.GetString(4),
            DateOrNull(reader, 5),
            reader.GetString(6),
            reader.IsDBNull(7) ? null : reader.GetString(7),
            reader.GetString(8),
            reader.GetString(9),
            DateOrNull(reader, 10),
            reader.GetDecimal(11));
    }

    private static Row ReadRow(DbDataReader reader) =>
        new(DateOrNull(reader, 0), reader.GetInt64(1), reader.GetDecimal(2), ReadClaim(reader));

    private sealed record Row(DateOnly? LoadDate, long Total, decimal Balance, NegotiationClaim? Claim);
}
