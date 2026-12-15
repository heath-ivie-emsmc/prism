using System.Data.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;
using Prism.Infrastructure.Metrics;
using Prism.Infrastructure.Warehouse;
using Prism.Testing.Common;
using Prism.Tests.Integration.Persistence;

namespace Prism.Tests.Integration.Metrics;

public sealed class OpenNegotiationsMetricTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    internal const string Rotor = "Mercy Flights - Rotor";
    internal const string Fixed = "Mercy Flights - Fixed";
    internal const string PhiMarker = "PHI-NEGOTIATION-MARKER";

    private static readonly SemaphoreSlim SeedLock = new(1, 1);
    private static readonly ReportingDivision RotorDivision = new("rotor", Rotor);
    private static readonly ReportingDivision FixedDivision = new("fixed", Fixed);

    internal static readonly string[] SeededTracks = ["Commercial Ins Review/Appeal", "Medicaid Review/Appeal", "Second Level Appeal"];

    internal sealed record Seed(
        long Encounter,
        string? Track,
        decimal? Balance,
        string? Los = "Rotor Wing",
        string Division = Rotor,
        int Provider = 2026,
        string Load = "2026-11-21",
        string? Step = PhiMarker);

    private static readonly Seed[] Claims =
    [
        new(1, "Commercial Ins Review/Appeal", 100m),
        new(2, "  commercial ins REVIEW/appeal ", 50m, Los: "Fixed Wing", Division: Fixed),
        new(3, "Commercial\tIns  Review/Appeal", -40m),
        new(4, "Medicaid Review/Appeal", 25.5m, Los: "BLS", Division: Fixed),
        new(5, "Medicaid Review/Appeal", null, Los: null),
        new(6, "Second Level Appeal", 0m),
        new(7, "Facility Appeal", 900m),
        new(8, PhiMarker, 900m),
        new(9, null, 900m),
        new(10, "Commercial Ins Review/Appeal", 7777m, Provider: 777),
        new(11, "Commercial Ins Review/Appeal", 8888m, Load: "2026-11-20"),
        new(12, "Commercial Ins Review/Appeal Extra", 900m),
    ];

    private sealed class Recording(IWarehouse inner) : IWarehouse
    {
        public List<string> Sql { get; } = [];

        public Task<IReadOnlyList<T>> QueryAsync<T>(WarehouseQuery query, Func<DbDataReader, T> map, CancellationToken cancellationToken)
        {
            Sql.Add(query.Sql);
            return inner.QueryAsync(query, map, cancellationToken);
        }
    }

    internal static async Task<NpgsqlWarehouse> SeedAsync(PostgresFixture postgres, IEnumerable<Seed> rows, CancellationToken ct)
    {
        await using var admin = new NpgsqlConnection(TestDatabaseGuard.Assert(postgres.ConnectionString));
        await admin.OpenAsync(ct);
        await using (var ddl = new NpgsqlCommand(
            """
            CREATE SCHEMA IF NOT EXISTS reporting;
            DROP TABLE IF EXISTS reporting.trip_detail_snapshot;
            CREATE TABLE reporting.trip_detail_snapshot (
                snapshot_date date NOT NULL, encounter_id bigint NOT NULL, provider_id int NOT NULL, level_of_service text, reporting_division text,
                track text, step text, balance_due numeric, prim_pay text, run_number text,
                patient_first_name text, patient_last_name text, patient_ssn text, patient_dob text, patient_address text);
            """,
            admin))
        {
            await ddl.ExecuteNonQueryAsync(ct);
        }

        foreach (Seed row in rows)
        {
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO reporting.trip_detail_snapshot VALUES (@load::date, @enc, @prov, @los, @div, @track, @step, @balance, @pm, @pm, @pm, @pm, @pm, @pm, @pm)
                """,
                admin);
            insert.Parameters.AddWithValue("load", row.Load);
            insert.Parameters.AddWithValue("enc", row.Encounter);
            insert.Parameters.AddWithValue("prov", row.Provider);
            insert.Parameters.AddWithValue("los", (object?)row.Los ?? DBNull.Value);
            insert.Parameters.AddWithValue("div", row.Division);
            insert.Parameters.AddWithValue("track", (object?)row.Track ?? DBNull.Value);
            insert.Parameters.AddWithValue("step", (object?)row.Step ?? DBNull.Value);
            insert.Parameters.AddWithValue("balance", (object?)row.Balance ?? DBNull.Value);
            insert.Parameters.AddWithValue("pm", PhiMarker);
            await insert.ExecuteNonQueryAsync(ct);
        }

        var options = new PrismWarehouseOptions { ConnectionString = postgres.ConnectionString };
        return new NpgsqlWarehouse(WarehouseDataSourceFactory.Create(options), Options.Create(options), NullLogger<NpgsqlWarehouse>.Instance);
    }

    private async Task<(OpenNegotiationsMetric Metric, Recording Warehouse)> NewAsync(IEnumerable<Seed>? rows = null, string[]? groups = null)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await SeedLock.WaitAsync(ct);
        try
        {
            var warehouse = new Recording(await SeedAsync(postgres, rows ?? Claims, ct));
            var options = Options.Create(new OpenNegotiationsOptions { Groups = string.Join(OpenNegotiationsOptions.Separator, groups ?? SeededTracks) });
            return (new OpenNegotiationsMetric(warehouse, new FakeProviderResolver(null), options), warehouse);
        }
        finally
        {
            SeedLock.Release();
        }
    }

    private static Task<OpenNegotiations> GetAsync(OpenNegotiationsMetric metric, ServiceLineFilter line = ServiceLineFilter.Both, ReportingDivision? division = null) =>
        metric.GetOpenNegotiationsAsync(2026, line, division, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Each_configured_whole_track_group_with_claims_on_the_newest_load_is_one_row_with_its_count_and_positive_balance()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync();

        OpenNegotiations result = await GetAsync(metric);

        Assert.Equal("open_negotiations", result.Metric.Key);
        Assert.Equal(
            [("commercial-ins-review-appeal", "Commercial Ins Review/Appeal", 3, 150m), ("medicaid-review-appeal", "Medicaid Review/Appeal", 2, 25.5m), ("second-level-appeal", "Second Level Appeal", 1, 0m)],
            result.Rows.Select(r => (r.Group.Key, r.Group.Name, r.Claims, r.BalanceDue)));
    }

    [Fact]
    public async Task The_rows_add_up_to_the_total()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync();

        OpenNegotiations result = await GetAsync(metric);

        Assert.Equal((6, 175.5m), (result.TotalClaims, result.TotalBalanceDue));
        Assert.Equal(result.TotalClaims, result.Rows.Sum(r => r.Claims));
        Assert.Equal(result.TotalBalanceDue, result.Rows.Sum(r => r.BalanceDue));
    }

    [Fact]
    public async Task A_claim_with_a_credit_balance_counts_in_its_track_but_never_reduces_the_balance()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync([new(1, "Second Level Appeal", -500m), new(2, "Second Level Appeal", 20m)]);

        OpenNegotiations result = await GetAsync(metric);

        Assert.Equal([(2, 20m)], result.Rows.Select(r => (r.Claims, r.BalanceDue)));
    }

    [Fact]
    public async Task A_track_name_matches_trimmed_ignoring_case_and_with_spacing_and_control_characters_collapsed()
    {
        Seed[] rows =
        [
            new(1, "  second LEVEL appeal  ", 1m),
            new(2, "Second\tLevel\r\nAppeal", 1m),
            new(3, "Second\aLevel Appeal", 1m),
            new(4, "Second Level Appeals", 1m),
            new(5, "Second-Level Appeal", 1m),
        ];
        (OpenNegotiationsMetric metric, _) = await NewAsync(rows);

        OpenNegotiations result = await GetAsync(metric);

        Assert.Equal([("second-level-appeal", 3)], result.Rows.Select(r => (r.Group.Key, r.Claims)));
    }

    [Fact]
    public async Task A_configured_name_with_odd_spacing_and_case_still_matches()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync([new(1, "Second Level Appeal", 1m)], ["  SECOND   level appeal "]);

        OpenNegotiations result = await GetAsync(metric);

        Assert.Equal([("second-level-appeal", "SECOND   level appeal", 1)], result.Rows.Select(r => (r.Group.Key, r.Group.Name, r.Claims)));
    }

    [Fact]
    public async Task With_no_claims_in_any_configured_track_there_are_no_rows_and_a_zero_total()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync([new(1, "Facility Appeal", 10m), new(2, null, 10m)]);

        OpenNegotiations result = await GetAsync(metric);

        Assert.Empty(result.Rows);
        Assert.Equal((0, 0m), (result.TotalClaims, result.TotalBalanceDue));
    }

    [Fact]
    public async Task The_service_line_narrows_the_figures()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync();

        OpenNegotiations air = await GetAsync(metric, ServiceLineFilter.Air);
        OpenNegotiations ground = await GetAsync(metric, ServiceLineFilter.Ground);

        Assert.Equal([("commercial-ins-review-appeal", 3), ("second-level-appeal", 1)], air.Rows.Select(r => (r.Group.Key, r.Claims)));
        Assert.Equal([("medicaid-review-appeal", 2)], ground.Rows.Select(r => (r.Group.Key, r.Claims)));
        Assert.Equal((await GetAsync(metric)).TotalClaims, air.TotalClaims + ground.TotalClaims);
    }

    private static async Task<int> TotalAsync(OpenNegotiationsMetric metric, ReportingDivision? division) =>
        (await GetAsync(metric, division: division)).TotalClaims;

    [Fact]
    public async Task A_division_narrows_the_figures_and_the_divisions_of_the_provider_add_up_to_no_division()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync();

        int all = await TotalAsync(metric, null);
        int rotor = await TotalAsync(metric, RotorDivision);
        int fixedClaims = await TotalAsync(metric, FixedDivision);

        Assert.Equal((4, 2), (rotor, fixedClaims));
        Assert.Equal(all, rotor + fixedClaims);
    }

    [Theory]
    [InlineData("Other Provider - Base")]
    [InlineData("Mercy Flights - Rotor - Old AR 2019")]
    [InlineData("x' OR '1'='1")]
    [InlineData("")]
    public async Task A_division_name_that_is_not_the_providers_matches_nothing_and_is_only_ever_a_bound_value(string name)
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync();

        int total = await TotalAsync(metric, new ReportingDivision("k", name));

        Assert.Equal(name.Length == 0 ? await TotalAsync(metric, null) : 0, total);
    }

    [Fact]
    public async Task The_query_reads_no_patient_payer_or_claim_column_and_returns_no_warehouse_text()
    {
        (OpenNegotiationsMetric metric, Recording warehouse) = await NewAsync();

        OpenNegotiations result = await GetAsync(metric);

        string[] forbidden = ["patient", "ssn", "dob", "address", "prim_pay", "run_number"];
        Assert.Single(warehouse.Sql);
        Assert.All(forbidden, word => Assert.DoesNotContain(word, warehouse.Sql[0], StringComparison.OrdinalIgnoreCase));
        Assert.All(result.Rows, r => Assert.Contains(r.Group.Name, SeededTracks));
    }

    private static readonly string[] StepGroups = ["IDR Claim Processing > IDR Submitted", "IDR Claim Processing > Claim on Hold", "Balance Billing Appeal"];

    private static readonly Seed[] StepClaims =
    [
        new(1, "IDR Claim Processing", 10m, Step: "IDR Submitted"),
        new(2, " idr claim  PROCESSING", 5m, Step: " idr\t SUBMITTED "),
        new(3, "IDR Claim Processing", 7m, Step: "Claim on Hold", Los: "BLS", Division: Fixed),
        new(4, "IDR Claim Processing", 100m, Step: "Account Review"),
        new(5, "IDR Claim Processing", 100m, Step: null),
        new(6, "Balance Billing Appeal", 3m, Step: "Sent Appeal Letter"),
        new(7, "Balance Billing Appeal", 4m, Step: null),
        new(8, "Other Track", 100m, Step: "IDR Submitted"),
        new(9, "IDR Claim Processing", 100m, Step: "IDR Submitted", Load: "2026-11-20"),
    ];

    [Fact]
    public async Task A_step_group_counts_the_claims_at_that_step_of_its_track_with_step_text_cleaned_like_track_text()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync(StepClaims, StepGroups);

        OpenNegotiations result = await GetAsync(metric);

        Assert.Contains(("idr-claim-processing--idr-submitted", "IDR Submitted", 2, 15m), result.Rows.Select(r => (r.Group.Key, r.Group.Name, r.Claims, r.BalanceDue)));
        Assert.Contains(("idr-claim-processing--claim-on-hold", "Claim on Hold", 1, 7m), result.Rows.Select(r => (r.Group.Key, r.Group.Name, r.Claims, r.BalanceDue)));
    }

    [Fact]
    public async Task A_whole_track_group_counts_its_claims_at_any_step_or_none()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync(StepClaims, StepGroups);

        OpenNegotiations result = await GetAsync(metric);

        Assert.Contains(("balance-billing-appeal", "Balance Billing Appeal", 2, 7m), result.Rows.Select(r => (r.Group.Key, r.Group.Name, r.Claims, r.BalanceDue)));
    }

    [Fact]
    public async Task A_step_that_is_not_configured_and_the_same_step_in_another_track_are_not_counted()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync(StepClaims, StepGroups);

        OpenNegotiations result = await GetAsync(metric);

        Assert.Equal((5, 29m), (result.TotalClaims, result.TotalBalanceDue));
    }

    [Fact]
    public async Task Step_group_rows_are_ordered_by_claims_then_name_and_add_up_to_the_total()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync(StepClaims, StepGroups);

        OpenNegotiations result = await GetAsync(metric);

        Assert.Equal(["Balance Billing Appeal", "IDR Submitted", "Claim on Hold"], result.Rows.Select(r => r.Group.Name));
        Assert.Equal(result.TotalClaims, result.Rows.Sum(r => r.Claims));
    }

    [Fact]
    public async Task A_step_group_honors_the_service_line()
    {
        (OpenNegotiationsMetric metric, _) = await NewAsync(StepClaims, StepGroups);

        OpenNegotiations ground = await GetAsync(metric, ServiceLineFilter.Ground);

        Assert.Equal([("idr-claim-processing--claim-on-hold", 1)], ground.Rows.Select(r => (r.Group.Key, r.Claims)));
    }
}
