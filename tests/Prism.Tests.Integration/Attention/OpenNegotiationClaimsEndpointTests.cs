using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Prism.Application.Attention;
using Prism.Application.Audit;
using Prism.Application.Auth;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;
using Prism.Infrastructure.Metrics;
using Prism.Infrastructure.Warehouse;
using Prism.Testing.Common;
using Prism.Tests.Integration.Auth;
using Prism.Tests.Integration.Metrics;
using Prism.Tests.Integration.Persistence;

namespace Prism.Tests.Integration.Attention;

[Collection(LogCaptureGroup.Name)]
public sealed class OpenNegotiationClaimsEndpointTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Base = "/api/v1/providers/100/claims/attention/open_negotiations";
    private const string Commercial = "commercial-ins-review-appeal";
    private const string SecondLevel = "second-level-appeal";
    private const string PatientMarker = "PATIENTCOLUMN";
    private const string FacilityOnHold = "facility-appeal--on-hold";
    private const string LongKey = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa--bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string Groups = "Commercial Ins Review/Appeal;Second Level Appeal;=Formula Track;@\"Quoted\" Track;Facility Appeal > On Hold;aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa > bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private static readonly SemaphoreSlim SeedLock = new(1, 1);
    private static readonly string[] WithClaims = [Permissions.App, Permissions.DashboardView, Permissions.ClaimsView];
    private static readonly string[] WithoutClaims = [Permissions.App, Permissions.DashboardView, Permissions.ViewsManage];

    private async Task<NpgsqlWarehouse> SeedAsync(int maxRows = 10_000)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await SeedLock.WaitAsync(ct);
        try
        {
            await using var admin = new NpgsqlConnection(TestDatabaseGuard.Assert(postgres.ConnectionString));
            await admin.OpenAsync(ct);
            await using var seed = new NpgsqlCommand(
                """
                CREATE SCHEMA IF NOT EXISTS reporting;
                DROP TABLE IF EXISTS reporting.trip_detail_snapshot;
                CREATE TABLE reporting.trip_detail_snapshot (
                    snapshot_date date NOT NULL, encounter_id bigint NOT NULL, provider_id int NOT NULL, run_number text, dos date, level_of_service text,
                    reporting_division text, track text, step text, last_event_date timestamp, balance_due numeric(18,2), prim_pay text, prim_pay_category text,
                    patient_first_name text, patient_last_name text, ssn text, dob date, haddr text);

                INSERT INTO reporting.trip_detail_snapshot VALUES
                    ('2026-12-14', 1001, 2274, 'RW-1001', '2026-10-02', 'Rotor Wing', 'Mercy - North', 'Commercial Ins Review/Appeal', 'Sent Appeal Letter', '2026-12-01 10:30', 500.00, 'BLUE CROSS', 'Commercial', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 1002, 2274, '  ', '2026-10-03', 'Rotor Wing', 'Mercy - North - Old AR 2019', '  commercial ins REVIEW/appeal ', E'Account \t  Review', NULL, 300.00, E'BLUE\tCROSS', 'Commercial', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 1003, 2274, 'RW-1003', '2026-10-04', 'Fixed Wing', 'Mercy - South', 'Commercial Ins Review/Appeal', NULL, '2026-11-30', -50.00, 'AETNA', NULL, 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 1004, 2274, 'G-1004', '2026-10-05', 'ALS', 'Mercy - North', 'Commercial Ins Review/Appeal', 'On Hold', '2026-12-10', 200.00, 'AETNA', 'Commercial', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 1005, 2274, 'G-1005', '2026-10-06', 'ALS', 'Mercy - North', 'Second Level Appeal', 'PHISTEPMARKER', '2026-12-11', 75.00, 'PHIPAYERMARKER', 'Medicaid', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 1006, 2274, 'G-1006', '2026-10-07', 'ALS', 'Mercy - North', 'Facility Appeal', 'On Hold', '2026-12-11', 999.00, 'FACILITY PAYER', 'Commercial', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 1007, 2274, 'G-1007', '2026-10-07', 'ALS', 'Mercy - North', 'PHITRACKMARKER', 'On Hold', '2026-12-11', 999.00, 'MARKER TRACK PAYER', 'Commercial', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 1501, 2274, '=1+1', '2026-10-09', 'ALS', '-DIV', '=Formula Track', '=STEP', '2026-12-12', 1.00, '+PAY', '@CAT', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 1502, 2274, '@"R"', '2026-10-10', 'ALS', '=1"D"', '@"Quoted" Track', '+"S"', '2026-12-13', 2.00, '=HYPERLINK("http://x")', '-"C"', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-01', 1001, 2274, 'OLD-1001', '2026-10-02', 'Rotor Wing', 'Mercy - North', 'Commercial Ins Review/Appeal', 'Sent Appeal Letter', NULL, 8888.00, 'OLD LOAD PAYER', 'Commercial', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN'),
                    ('2026-12-14', 7001, 777, 'X-7001', '2026-10-02', 'Rotor Wing', 'Elsewhere', 'Commercial Ins Review/Appeal', 'Sent Appeal Letter', NULL, 7777.00, 'OTHER PROVIDER PLAN', 'Commercial', 'PATIENTCOLUMN', 'PATIENTCOLUMN', 'PATIENTCOLUMN', '1950-01-01', 'PATIENTCOLUMN');
                """,
                admin);
            await seed.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            SeedLock.Release();
        }

        var options = new PrismWarehouseOptions { ConnectionString = postgres.ConnectionString, MaxRows = maxRows };
        return new NpgsqlWarehouse(WarehouseDataSourceFactory.Create(options), Options.Create(options), NullLogger<NpgsqlWarehouse>.Instance);
    }

    private static FakeProviderResolver Providers() => new(new Dictionary<int, int> { [100] = 2274 });

    private static IOptions<OpenNegotiationsOptions> GroupOptions() => Options.Create(new OpenNegotiationsOptions { Groups = Groups });

    private async Task<AuthTestFactory> NewFactoryAsync(int maxRows = 10_000, bool failReads = false)
    {
        NpgsqlWarehouse warehouse = await SeedAsync(maxRows);
        var factory = new AuthTestFactory(configureServices: services =>
        {
            services.RemoveAll<IWarehouse>();
            services.AddSingleton<IWarehouse>(warehouse);
            services.RemoveAll<IWarehouseProviderResolver>();
            services.AddSingleton<IWarehouseProviderResolver>(Providers());
            services.RemoveAll<IProviderDivisionDirectory>();
            services.AddSingleton<IProviderDivisionDirectory>(new FakeDivisions());
            services.RemoveAll<IDataThroughReader>();
            services.AddSingleton<IDataThroughReader>(new FixedDataThrough());
            services.PostConfigure<OpenNegotiationsOptions>(options => options.Groups = Groups);
            if (failReads)
            {
                services.RemoveAll<IOpenNegotiationClaims>();
                services.AddSingleton<IOpenNegotiationClaims>(new FailingAfterRead(new OpenNegotiationClaimsReader(warehouse, Providers(), GroupOptions())));
            }
        });
        factory.Directory.Providers.Clear();
        factory.Directory.Providers.AddRange([new ProviderScope("100", "Mercy Air", []), new ProviderScope("200", "Limited", ["9"])]);
        return factory;
    }

    private static async Task<(HttpStatusCode Status, string Text, HttpResponseMessage Response)> RequestAsync(AuthTestFactory factory, string url, params string[] permissions)
    {
        using CookieClient client = factory.NewSignedInClientAs(7, "tester", permissions);
        HttpResponseMessage response = await client.GetAsync(url);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), response);
    }

    private static IEnumerable<(string?, decimal)> Rows(JsonElement body) =>
        body.GetProperty("claims").EnumerateArray().Select(c => (c.GetProperty("claimRef").GetString(), c.GetProperty("balanceDue").GetDecimal()));

    [Fact]
    public async Task A_user_with_the_claims_permission_gets_the_tracks_claims_largest_balance_first_and_one_audit_record()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, HttpResponseMessage response) = await RequestAsync(factory, $"{Base}?track={Commercial}", WithClaims);

        Assert.Equal(HttpStatusCode.OK, status);
        JsonElement body = JsonElement.Parse(text);
        Assert.Equal(("open_negotiations", Commercial, "Commercial Ins Review/Appeal", "all", "2026-12-14"), (body.GetProperty("check").GetString(), body.GetProperty("track").GetProperty("key").GetString(), body.GetProperty("track").GetProperty("name").GetString(), body.GetProperty("serviceLine").GetString(), body.GetProperty("snapshotDate").GetString()));
        Assert.Equal([("RW-1001", 500.00m), ("1002", 300.00m), ("G-1004", 200.00m), ("RW-1003", -50.00m)], Rows(body));
        Assert.Equal((4, 1000.00m), (body.GetProperty("total").GetInt32(), body.GetProperty("balanceDue").GetDecimal()));
        Assert.Equal(new AuditCall(100, 7, AuditActions.ClaimsList, "open_negotiations", "202612", 4, Commercial), Assert.Single(factory.Audit.Calls));
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Null(response.Headers.ETag);
        response.Dispose();
    }

    [Fact]
    public async Task Each_claim_has_the_ac6_columns_with_payer_step_and_division_cleaned_and_the_configured_track_name()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (_, string text, _) = await RequestAsync(factory, $"{Base}?track={Commercial}", WithClaims);

        JsonElement[] claims = [.. JsonElement.Parse(text).GetProperty("claims").EnumerateArray()];
        JsonElement first = claims[0];
        Assert.Equal(
            ("1001", "RW-1001", "2026-10-02", "BLUE CROSS", "Commercial", "Mercy - North", "Commercial Ins Review/Appeal", "Sent Appeal Letter", "2026-12-01"),
            (first.GetProperty("id").GetString(), first.GetProperty("claimRef").GetString(), first.GetProperty("serviceDate").GetString(), first.GetProperty("payer").GetString(), first.GetProperty("payerCategory").GetString(), first.GetProperty("reportingDivision").GetString(), first.GetProperty("track").GetString(), first.GetProperty("step").GetString(), first.GetProperty("lastActionDate").GetString()));
        JsonElement second = claims[1];
        Assert.Equal(
            ("BLUE CROSS", "Mercy - North", "Commercial Ins Review/Appeal", "Account Review", JsonValueKind.Null),
            (second.GetProperty("payer").GetString(), second.GetProperty("reportingDivision").GetString(), second.GetProperty("track").GetString(), second.GetProperty("step").GetString(), second.GetProperty("lastActionDate").ValueKind));
        Assert.Equal(("Not recorded", JsonValueKind.Null), (claims[3].GetProperty("step").GetString(), claims[3].GetProperty("payerCategory").ValueKind));
    }

    [Theory]
    [InlineData("", ServiceLineFilter.Both, null)]
    [InlineData("&serviceLine=air", ServiceLineFilter.Air, null)]
    [InlineData("&serviceLine=ground", ServiceLineFilter.Ground, null)]
    [InlineData("&division=north", ServiceLineFilter.Both, "north")]
    [InlineData("&serviceLine=air&division=south", ServiceLineFilter.Air, "south")]
    public async Task The_count_and_positive_balance_equal_the_metrics_row_for_the_same_filters(string query, ServiceLineFilter line, string? divisionKey)
    {
        using AuthTestFactory factory = await NewFactoryAsync();
        NpgsqlWarehouse warehouse = await SeedAsync();
        var metric = new OpenNegotiationsMetric(warehouse, Providers(), GroupOptions());
        ReportingDivision? division = divisionKey is null ? null : FakeDivisions.All.Single(d => d.Key == divisionKey);

        OpenNegotiations figures = await metric.GetOpenNegotiationsAsync(100, line, division, TestContext.Current.CancellationToken);
        OpenNegotiationsRow row = Assert.Single(figures.Rows, r => r.Group.Key == Commercial);
        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}?track={Commercial}{query}", WithClaims);

        Assert.Equal(HttpStatusCode.OK, status);
        JsonElement body = JsonElement.Parse(text);
        Assert.Equal((row.Claims, row.BalanceDue), (body.GetProperty("total").GetInt32(), body.GetProperty("balanceDue").GetDecimal()));
    }

    [Theory]
    [InlineData(Commercial)]
    [InlineData(FacilityOnHold)]
    public async Task The_list_and_export_counts_equal_the_metrics_row_for_a_whole_track_group_and_a_step_group(string key)
    {
        using AuthTestFactory factory = await NewFactoryAsync();
        NpgsqlWarehouse warehouse = await SeedAsync();
        var metric = new OpenNegotiationsMetric(warehouse, Providers(), GroupOptions());

        OpenNegotiations figures = await metric.GetOpenNegotiationsAsync(100, ServiceLineFilter.Both, null, TestContext.Current.CancellationToken);
        OpenNegotiationsRow row = Assert.Single(figures.Rows, r => r.Group.Key == key);
        (_, string text, _) = await RequestAsync(factory, $"{Base}?track={key}", WithClaims);
        (HttpStatusCode exportStatus, string csv, _) = await RequestAsync(factory, $"{Base}/export?track={key}", WithClaims);

        JsonElement body = JsonElement.Parse(text);
        Assert.Equal((row.Claims, row.BalanceDue), (body.GetProperty("total").GetInt32(), body.GetProperty("balanceDue").GetDecimal()));
        Assert.Equal(HttpStatusCode.OK, exportStatus);
        Assert.Equal(row.Claims, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length - 1);
    }

    [Fact]
    public async Task A_step_group_lists_only_the_claims_at_that_step_named_by_the_step_with_the_configured_track_and_audits_its_key()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}?track={FacilityOnHold}", WithClaims);

        Assert.Equal(HttpStatusCode.OK, status);
        JsonElement body = JsonElement.Parse(text);
        Assert.Equal((FacilityOnHold, "On Hold"), (body.GetProperty("track").GetProperty("key").GetString(), body.GetProperty("track").GetProperty("name").GetString()));
        JsonElement claim = Assert.Single(body.GetProperty("claims").EnumerateArray());
        Assert.Equal(("G-1006", "Facility Appeal", "On Hold"), (claim.GetProperty("claimRef").GetString(), claim.GetProperty("track").GetString(), claim.GetProperty("step").GetString()));
        Assert.Equal(new AuditCall(100, 7, AuditActions.ClaimsList, "open_negotiations", "202612", 1, FacilityOnHold), Assert.Single(factory.Audit.Calls));
    }

    [Fact]
    public async Task A_configured_group_key_of_the_longest_length_is_accepted()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}?track={LongKey}", WithClaims);

        Assert.Equal(OpenNegotiationsOptions.MaxKeyLength, LongKey.Length);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal((LongKey, 0), (JsonElement.Parse(text).GetProperty("track").GetProperty("key").GetString(), JsonElement.Parse(text).GetProperty("total").GetInt32()));
    }

    [Fact]
    public async Task A_division_keeps_its_claims_with_old_ar_names_folded()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}?track={Commercial}&division=north", WithClaims);

        Assert.Equal(HttpStatusCode.OK, status);
        JsonElement body = JsonElement.Parse(text);
        Assert.Equal([("RW-1001", 500.00m), ("1002", 300.00m), ("G-1004", 200.00m)], Rows(body));
        Assert.Equal(("north", "Mercy - North"), (body.GetProperty("division").GetString(), body.GetProperty("divisionName").GetString()));
    }

    [Fact]
    public async Task Pages_are_cut_in_the_database_and_the_total_and_balance_cover_every_match()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (_, string text, _) = await RequestAsync(factory, $"{Base}?track={Commercial}&page=2&pageSize=2", WithClaims);

        JsonElement body = JsonElement.Parse(text);
        Assert.Equal([("G-1004", 200.00m), ("RW-1003", -50.00m)], Rows(body));
        Assert.Equal((4, 1000.00m, 2, 2), (body.GetProperty("total").GetInt32(), body.GetProperty("balanceDue").GetDecimal(), body.GetProperty("page").GetInt32(), body.GetProperty("pageSize").GetInt32()));
        Assert.Equal(2, Assert.Single(factory.Audit.Calls).RowCount);
    }

    [Fact]
    public async Task No_patient_column_another_providers_claim_an_older_load_or_another_track_is_returned()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (_, string list, _) = await RequestAsync(factory, $"{Base}?track={Commercial}&pageSize=100", WithClaims);
        (_, string export, _) = await RequestAsync(factory, $"{Base}/export?track={Commercial}", WithClaims);

        foreach (string text in new[] { list, export })
        {
            Assert.DoesNotContain(PatientMarker, text, StringComparison.Ordinal);
            Assert.DoesNotContain("1950-01-01", text, StringComparison.Ordinal);
            Assert.DoesNotContain("OTHER PROVIDER PLAN", text, StringComparison.Ordinal);
            Assert.DoesNotContain("OLD", text, StringComparison.Ordinal);
            Assert.DoesNotContain("FACILITY PAYER", text, StringComparison.Ordinal);
            Assert.DoesNotContain("commercial ins REVIEW", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Without_the_claims_permission_the_list_and_the_export_are_refused_and_nothing_is_audited()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        foreach (string url in new[] { $"{Base}?track={Commercial}", $"{Base}/export?track={Commercial}" })
        {
            (HttpStatusCode status, string text, _) = await RequestAsync(factory, url, WithoutClaims);

            Assert.Equal(HttpStatusCode.Forbidden, status);
            Assert.DoesNotContain("RW-1001", text, StringComparison.Ordinal);
            Assert.DoesNotContain("BLUE CROSS", text, StringComparison.Ordinal);
        }

        Assert.Empty(factory.Audit.Calls);
    }

    [Theory]
    [InlineData("/api/v1/providers/999/claims/attention/open_negotiations?track=commercial-ins-review-appeal")]
    [InlineData("/api/v1/providers/999/claims/attention/open_negotiations/export?track=commercial-ins-review-appeal")]
    [InlineData("/api/v1/providers/200/claims/attention/open_negotiations?track=commercial-ins-review-appeal")]
    [InlineData("/api/v1/providers/200/claims/attention/open_negotiations/export?track=commercial-ins-review-appeal")]
    public async Task Another_provider_or_a_facility_limited_user_is_not_found_and_nothing_is_audited(string url)
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, url, WithClaims);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.DoesNotContain("BLUE CROSS", text, StringComparison.Ordinal);
        Assert.Empty(factory.Audit.Calls);
    }

    [Theory]
    [InlineData("")]
    [InlineData("track=")]
    [InlineData("track=ZZ-MARKER-ZZ")]
    [InlineData("track=Commercial%20Ins%20Review%2FAppeal")]
    [InlineData("track=COMMERCIAL-INS-REVIEW-APPEAL")]
    [InlineData("track=facility-appeal")]
    [InlineData("track=on-hold")]
    [InlineData("track=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa--bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb")]
    [InlineData("track=facility-appeal-on-hold")]
    [InlineData("track=phitrackmarker")]
    [InlineData("track=commercial-ins-review-appeal%27%20OR%20%271%27%3D%271")]
    [InlineData("track=commercial-ins-review-appeal-zz-marker-zz-yyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyyy")]
    public async Task A_track_that_is_not_a_configured_key_is_a_404_that_echoes_nothing_and_reads_or_audits_nothing(string query)
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        foreach (string url in new[] { $"{Base}?{query}", $"{Base}/export?{query}" })
        {
            (HttpStatusCode status, string text, _) = await RequestAsync(factory, url, WithClaims);

            Assert.Equal(HttpStatusCode.NotFound, status);
            Assert.DoesNotContain("MARKER", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Commercial", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("BLUE CROSS", text, StringComparison.Ordinal);
        }

        Assert.Empty(factory.Audit.Calls);
    }

    [Theory]
    [InlineData("serviceLine=ZZ-MARKER-ZZ")]
    [InlineData("serviceLine=Air,Ground")]
    [InlineData("division=ZZ-MARKER-ZZ")]
    [InlineData("division=elsewhere")]
    [InlineData("division=Mercy%20-%20North")]
    [InlineData("division=x%27%20OR%20%271%27%3D%271")]
    [InlineData("division=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=0")]
    [InlineData("page=1001")]
    public async Task A_bad_filter_or_page_is_a_400_that_echoes_no_value_and_reads_or_audits_nothing(string query)
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}?track={Commercial}&{query}", WithClaims);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.DoesNotContain("MARKER", text, StringComparison.Ordinal);
        Assert.DoesNotContain("elsewhere", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Mercy", text, StringComparison.Ordinal);
        Assert.DoesNotContain("OR '1'", text, StringComparison.Ordinal);
        Assert.DoesNotContain("aaaaaaaaaa", text, StringComparison.Ordinal);
        Assert.Empty(factory.Audit.Calls);
    }

    [Theory]
    [InlineData("serviceLine=ZZ-MARKER-ZZ")]
    [InlineData("division=elsewhere")]
    public async Task A_bad_filter_on_the_export_is_a_400_that_echoes_no_value(string query)
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}/export?track={Commercial}&{query}", WithClaims);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.DoesNotContain("MARKER", text, StringComparison.Ordinal);
        Assert.DoesNotContain("elsewhere", text, StringComparison.Ordinal);
        Assert.Empty(factory.Audit.Calls);
    }

    [Fact]
    public async Task A_request_flag_naming_trusted_state_is_ignored()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}?track={Commercial}&providerId=777&check=denied&isPhiAllowed=false&tracks=facility-appeal&audit=false", WithClaims);

        Assert.Equal(HttpStatusCode.OK, status);
        JsonElement body = JsonElement.Parse(text);
        Assert.Equal(("100", "open_negotiations", 4), (body.GetProperty("providerId").GetString(), body.GetProperty("check").GetString(), body.GetProperty("total").GetInt32()));
        Assert.DoesNotContain("OTHER PROVIDER PLAN", text, StringComparison.Ordinal);
        Assert.DoesNotContain("FACILITY PAYER", text, StringComparison.Ordinal);
        Assert.Single(factory.Audit.Calls);
    }

    [Fact]
    public async Task A_period_is_not_a_filter_of_the_check_and_without_a_track_it_is_not_found()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, _, _) = await RequestAsync(factory, $"{Base}?period=202610", WithClaims);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Empty(factory.Audit.Calls);
    }

    [Fact]
    public async Task The_export_is_a_csv_with_every_text_cell_neutralized_without_embedded_quotes_and_is_audited()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, HttpResponseMessage response) = await RequestAsync(factory, $"{Base}/export?track=formula-track", WithClaims);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Matches(@"^prism-needs-attention-open-negotiations-\d{4}-\d{2}-\d{2}\.csv$", response.Content.Headers.ContentDisposition?.FileName ?? "");
        string[] lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Equal("\"Claim\",\"Service date\",\"Payer\",\"Payer category\",\"Reporting division\",\"Track\",\"Step\",\"Last action date\",\"Balance due\"", lines[0]);
        Assert.Equal("\"'=1+1\",\"2026-10-09\",\"'+PAY\",\"'@CAT\",\"'-DIV\",\"'=Formula Track\",\"'=STEP\",\"2026-12-12\",\"1.00\"", lines[1]);
        Assert.Equal(new AuditCall(100, 7, AuditActions.ClaimsExport, "open_negotiations", "202612", 1, "formula-track"), Assert.Single(factory.Audit.Calls));
        response.Dispose();
    }

    [Fact]
    public async Task The_export_neutralizes_every_text_cell_with_embedded_quotes()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}/export?track=quoted-track", WithClaims);

        Assert.Equal(HttpStatusCode.OK, status);
        string[] lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Equal("\"'@\"\"R\"\"\",\"2026-10-10\",\"'=HYPERLINK(\"\"http://x\"\")\",\"'-\"\"C\"\"\",\"'=1\"\"D\"\"\",\"'@\"\"Quoted\"\" Track\",\"'+\"\"S\"\"\",\"2026-12-13\",\"2.00\"", lines[1]);
    }

    [Fact]
    public async Task The_export_has_the_same_claims_in_the_same_order_as_the_list_and_honors_the_filters()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}/export?track={Commercial}&serviceLine=air&division=north", WithClaims);

        Assert.Equal(HttpStatusCode.OK, status);
        string[] lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("\"RW-1001\"", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("\"1002\"", lines[2], StringComparison.Ordinal);
        Assert.Equal(new AuditCall(100, 7, AuditActions.ClaimsExport, "open_negotiations", "202612", 2, Commercial), Assert.Single(factory.Audit.Calls));
    }

    [Fact]
    public async Task More_claims_than_the_row_cap_is_a_422_with_no_rows_and_no_audit()
    {
        using AuthTestFactory factory = await NewFactoryAsync(maxRows: 2);

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}/export?track={Commercial}", WithClaims);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.DoesNotContain("BLUE CROSS", text, StringComparison.Ordinal);
        Assert.Empty(factory.Audit.Calls);
    }

    [Fact]
    public async Task Phi_read_before_a_warehouse_failure_and_markers_in_track_step_and_payer_never_reach_the_logs_or_the_response()
    {
        using AuthTestFactory failing = await NewFactoryAsync(failReads: true);

        (HttpStatusCode status, string text, _) = await RequestAsync(failing, $"{Base}?track={SecondLevel}&division=north", WithClaims);
        (HttpStatusCode exportStatus, string exportText, _) = await RequestAsync(failing, $"{Base}/export?track={SecondLevel}", WithClaims);
        (HttpStatusCode badTrack, string badText, _) = await RequestAsync(failing, $"{Base}?track=PHITRACKMARKER", WithClaims);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal((HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.NotFound), (status, exportStatus, badTrack));
        string[] markers = ["PHISTEPMARKER", "PHIPAYERMARKER", "PHITRACKMARKER", PatientMarker, "G-1005"];
        foreach (string marker in markers)
        {
            Assert.DoesNotContain(marker, text + exportText + badText, StringComparison.Ordinal);
            Assert.DoesNotContain(failing.Logs.Entries, entry => entry.Text.Contains(marker, StringComparison.Ordinal));
        }

        Assert.Empty(failing.Audit.Calls);
    }

    [Fact]
    public async Task A_successful_read_with_markers_in_step_and_payer_logs_none_of_them()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        (HttpStatusCode status, string text, _) = await RequestAsync(factory, $"{Base}?track={SecondLevel}", WithClaims);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("PHISTEPMARKER", text, StringComparison.Ordinal);
        foreach (string marker in new[] { "PHISTEPMARKER", "PHIPAYERMARKER", "G-1005" })
        {
            Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Text.Contains(marker, StringComparison.Ordinal));
        }
    }

    private sealed class FailingAfterRead(IOpenNegotiationClaims inner) : IOpenNegotiationClaims
    {
        public async Task<NegotiationClaims> GetClaimsAsync(int providerId, NegotiationClaimsFilter filter, AttentionPage? page, CancellationToken cancellationToken)
        {
            NegotiationClaims read = await inner.GetClaimsAsync(providerId, filter, page, cancellationToken);
            string phi = string.Join(" ", read.Claims.Select(c => $"{c.ClaimRef} {c.Payer} {c.Step}"));
            throw new WarehouseUnavailableException(new InvalidOperationException($"{phi} {PatientMarker} PHITRACKMARKER"));
        }
    }

    private sealed class FakeDivisions : IProviderDivisionDirectory
    {
        public static readonly ReportingDivision[] All = [new("north", "Mercy - North"), new("south", "Mercy - South")];

        public Task<IReadOnlySet<string>> GetFacilityIdsAsync(int portalCompanyId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<string>>(portalCompanyId == 200 ? new HashSet<string> { "9", "10" } : []);

        public Task<IReadOnlyList<ReportingDivision>> GetReportingDivisionsAsync(int portalCompanyId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ReportingDivision>>(portalCompanyId == 100 ? All : []);
    }

    private sealed class FixedDataThrough : IDataThroughReader
    {
        public Task<DateOnly?> GetAsync(int providerId, IReadOnlyList<DataThroughSource> sources, CancellationToken cancellationToken) =>
            Task.FromResult<DateOnly?>(new DateOnly(2026, 12, 14));
    }
}
