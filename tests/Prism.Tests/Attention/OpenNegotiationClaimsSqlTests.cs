using System.Text.RegularExpressions;
using Prism.Application.Attention;
using Prism.Infrastructure.Metrics;
using Prism.Infrastructure.Warehouse;

namespace Prism.Tests.Attention;

public sealed class OpenNegotiationClaimsSqlTests
{
    private static readonly string[] PatientColumns =
    [
        "patient", "ssn", "dob", "haddr", "hcity", "hstate", "hzip", "patient_number", "patient_first_name", "patient_last_name", "patient_dob", "patient_ssn",
        "patient_address", "prim_pay_member_id", "prim_pay_group_id", "origin_address", "origin_city", "origin_zip", "destination_address1", "destination_city",
        "destination_zip", "primary_icd", "secondary_icd",
    ];

    [Fact]
    public void The_query_names_no_patient_column()
    {
        string withoutLiterals = Regex.Replace(OpenNegotiationClaimsReader.ClaimsSql, "'[^']*'", "''", RegexOptions.None, TimeSpan.FromSeconds(1));
        foreach (string column in PatientColumns)
        {
            Assert.DoesNotMatch($@"\b{column}\b", withoutLiterals);
        }
    }

    [Fact]
    public void The_query_uses_the_metrics_scope_and_the_shared_group_predicate()
    {
        string sql = OpenNegotiationClaimsReader.ClaimsSql;

        Assert.Contains(TripSql.LatestLoad, sql, StringComparison.Ordinal);
        Assert.Contains(TripSql.ServiceLine, sql, StringComparison.Ordinal);
        Assert.Contains(DivisionSql.Filter, sql, StringComparison.Ordinal);
        Assert.Contains(NegotiationSql.GroupJoin, sql, StringComparison.Ordinal);
        Assert.Contains(ClaimAttentionSql.OwedBalance, sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_query_passes_the_warehouse_sql_policy_and_uses_the_provider_parameter()
    {
        WarehouseSqlAnalysis analysis = WarehouseSqlPolicy.Analyze(OpenNegotiationClaimsReader.ClaimsSql);

        Assert.Null(analysis.Violation);
        Assert.True(analysis.UsesProviderParameter);
    }

    [Fact]
    public void Payer_and_step_text_is_bounded_and_control_characters_are_collapsed()
    {
        string sql = OpenNegotiationClaimsReader.ClaimsSql;

        Assert.Contains("regexp_replace(left(prim_pay, 2000), '[[:cntrl:][:space:]]+', ' ', 'g')), 120)", sql, StringComparison.Ordinal);
        Assert.Contains("regexp_replace(left(step, 2000), '[[:cntrl:][:space:]]+', ' ', 'g')), 120)", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_query_never_returns_the_warehouse_track_text() =>
        Assert.DoesNotMatch(@"\btrack\b", OpenNegotiationClaimsReader.ClaimsSql.Replace(NegotiationSql.TrackMatch, "", StringComparison.Ordinal));

    [Fact]
    public void The_query_orders_by_balance_due_then_claim_reference()
    {
        Assert.Contains("ORDER BY balance_due DESC, claim_ref, encounter_id", OpenNegotiationClaimsReader.ClaimsSql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_period_claims_query_has_no_open_negotiations_form() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaimAttentionSql.ClaimsSql(AttentionPredicate.InNegotiationTrack));
}
