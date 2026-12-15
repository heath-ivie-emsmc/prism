using Microsoft.Extensions.Options;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;
using Prism.Infrastructure.Metrics;
using Prism.Infrastructure.Warehouse;

namespace Prism.Tests.Metrics;

public sealed class OpenNegotiationsTests
{
    private static OpenNegotiationsOptions With(params string[] tracks) => new() { Tracks = string.Join(OpenNegotiationsOptions.Separator, tracks) };

    [Theory]
    [InlineData("Commercial Ins Review/Appeal", "commercial-ins-review-appeal")]
    [InlineData("MCR 1st Level Appeal Letter", "mcr-1st-level-appeal-letter")]
    [InlineData("  Pend for Priority Appeal  ", "pend-for-priority-appeal")]
    [InlineData("GA  Comm--Ins / Review", "ga-comm-ins-review")]
    [InlineData("(Second) Level Appeal!", "second-level-appeal")]
    public void A_track_key_is_a_lowercase_slug_of_its_name(string name, string key) =>
        Assert.Equal(key, NegotiationTrack.KeyFor(name));

    [Fact]
    public void A_configured_track_keeps_its_trimmed_name_for_display() =>
        Assert.Equal(new NegotiationTrack("air-ins-review-appeal", "Air Ins Review/Appeal", "air ins review/appeal"), NegotiationTrack.From("  Air Ins Review/Appeal "));

    [Fact]
    public void The_match_name_is_lowercased_with_whitespace_and_control_characters_collapsed_like_the_sql_does() =>
        Assert.Equal("ga comm ins review/appeal", NegotiationTrack.MatchNameFor("  GA \t Comm\aIns  Review/Appeal  "));

    [Fact]
    public void The_placeholder_list_is_valid() =>
        Assert.Empty(With(
            "Commercial Ins Review/Appeal", "GA Comm Ins Review/Appeal", "Air Ins Review/Appeal", "Second Level Appeal", "Medicaid Review/Appeal", "GA Medicaid Review/Appeal",
            "MCR 1st Level Appeal Letter", "MCR 2nd Level Appeal Letter", "MCR 3rd Level Appeal Letter", "Pend for Priority Appeal", "Pending per review or appeal").Failures());

    [Theory]
    [InlineData("")]
    [InlineData(" ; ;; ")]
    public void An_empty_list_fails(string tracks) =>
        Assert.Single(new OpenNegotiationsOptions { Tracks = tracks }.Failures());

    [Fact]
    public void The_list_is_split_on_semicolons_trimmed_and_empty_segments_are_dropped() =>
        Assert.Equal(["Second Level Appeal", "Medicaid Review/Appeal"], new OpenNegotiationsOptions { Tracks = " Second Level Appeal ;; ;Medicaid Review/Appeal; " }.Names());

    [Fact]
    public void A_list_over_the_length_cap_fails_without_echoing_it()
    {
        string tracks = new('z', OpenNegotiationsOptions.MaxTracksLength + 1);

        IReadOnlyList<string> failures = new OpenNegotiationsOptions { Tracks = tracks }.Failures();

        Assert.Single(failures);
        Assert.DoesNotContain("zzzz", failures[0], StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_over_the_length_cap_configures_no_track() =>
        Assert.Empty(new OpenNegotiationsOptions { Tracks = new string('z', OpenNegotiationsOptions.MaxTracksLength + 1) }.Configured());

    [Fact]
    public async Task A_different_track_list_never_shares_a_cache_entry()
    {
        var cache = new RecordingCache();
        var first = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With("Second Level Appeal")));
        var second = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With("Second Level Appeal", "Medicaid Review/Appeal")));
        var renamed = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With("SECOND LEVEL APPEAL")));
        var same = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With(" Second Level Appeal ")));

        foreach (CachedOpenNegotiationsMetric metric in new[] { first, second, renamed, same })
        {
            _ = await metric.GetOpenNegotiationsAsync(2026, ServiceLineFilter.Both, null, TestContext.Current.CancellationToken);
        }

        Assert.Equal(3, cache.Parameters.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(cache.Parameters[0], cache.Parameters[3]);
    }

    private sealed class RecordingCache : IMetricCache
    {
        public List<string> Parameters { get; } = [];

        public Task<T> GetOrAddAsync<T>(int providerId, string metricKey, string parameters, IReadOnlyList<DataThroughSource> sources, Func<CancellationToken, Task<T>> compute, CancellationToken cancellationToken)
            where T : class
        {
            Parameters.Add(parameters);
            return compute(cancellationToken);
        }
    }

    private sealed class EmptyMetric : IOpenNegotiationsMetric
    {
        public Task<OpenNegotiations> GetOpenNegotiationsAsync(int providerId, ServiceLineFilter serviceLine, ReportingDivision? division, CancellationToken cancellationToken) =>
            Task.FromResult(new OpenNegotiations(IOpenNegotiationsMetric.Definition, serviceLine, []));
    }

    [Fact]
    public void Fifty_tracks_pass() =>
        Assert.Empty(With([.. Enumerable.Range(1, OpenNegotiationsOptions.MaxTracks).Select(i => $"Track {i}")]).Failures());

    [Fact]
    public void Fifty_one_tracks_fail() =>
        Assert.Single(With([.. Enumerable.Range(1, OpenNegotiationsOptions.MaxTracks + 1).Select(i => $"Track {i}")]).Failures());

    [Fact]
    public void A_name_of_32_characters_passes() =>
        Assert.Empty(With(new string('a', OpenNegotiationsOptions.MaxNameLength)).Failures());

    [Theory]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("Review\aAppeal")]
    [InlineData("///")]
    [InlineData("Révision Appeal")]
    [InlineData("Air Ins Review")]
    public void A_name_that_is_too_long_has_a_control_character_non_ascii_or_no_letter_or_digit_fails(string name) =>
        Assert.Single(With("Second Level Appeal", name).Failures());

    [Theory]
    [InlineData("Second Level Appeal", "second level appeal ")]
    [InlineData("Review/Appeal", "Review-Appeal")]
    public void Names_that_would_share_a_key_fail(string first, string second) =>
        Assert.Single(With(first, second).Failures());

    [Fact]
    public void The_failure_messages_name_the_setting_and_never_a_configured_name()
    {
        IReadOnlyList<string> failures = With("Secret Track Name", "SECRET TRACK NAME").Failures();

        Assert.NotEmpty(failures);
        Assert.All(failures, failure => Assert.Contains("OpenNegotiations:Tracks", failure, StringComparison.Ordinal));
        Assert.All(failures, failure => Assert.DoesNotContain("Secret", failure, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_query_passes_the_warehouse_sql_policy_and_uses_the_provider_parameter()
    {
        WarehouseSqlAnalysis analysis = WarehouseSqlPolicy.Analyze(OpenNegotiationsMetric.OpenNegotiationsSql);

        Assert.Null(analysis.Violation);
        Assert.True(analysis.UsesProviderParameter);
    }

    [Fact]
    public void The_query_uses_the_shared_track_predicate_the_newest_load_the_service_line_and_the_division()
    {
        string sql = OpenNegotiationsMetric.OpenNegotiationsSql;

        Assert.Contains(NegotiationSql.InTrack, sql, StringComparison.Ordinal);
        Assert.Contains(TripSql.LatestLoad, sql, StringComparison.Ordinal);
        Assert.Contains(TripSql.ServiceLine, sql, StringComparison.Ordinal);
        Assert.Contains(DivisionSql.Filter, sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_track_text_is_bounded_and_control_characters_are_collapsed_in_sql()
    {
        string clean = NegotiationSql.MatchName;

        Assert.Contains("left(COALESCE(track, ''), 2000)", clean, StringComparison.Ordinal);
        Assert.Contains("[[:cntrl:][:space:]]+", clean, StringComparison.Ordinal);
        Assert.Contains(", 120)", clean, StringComparison.Ordinal);
    }

    [Fact]
    public void The_query_selects_no_patient_claim_or_payer_column()
    {
        string[] forbidden = ["patient", "first_name", "last_name", "birth", "dob", "ssn", "address", "prim_pay", "run_number", "step", "denial_reason"];

        string sql = OpenNegotiationsMetric.OpenNegotiationsSql;

        Assert.All(forbidden, word => Assert.DoesNotContain(word, sql, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_catalog_entry_is_an_available_claims_tile_that_honors_service_line_and_division_but_not_the_period()
    {
        MetricCatalogEntry entry = MetricCatalog.Find("open_negotiations")!;

        Assert.Equal((MetricStatus.Available, "claims", FreshnessPolicy.DailyLoad, DivisionSupport.Supported), (entry.Status, entry.Category, entry.Freshness.Policy, entry.Context.DivisionSupport));
        Assert.Equal([MetricDimensions.ServiceLine, MetricDimensions.Division], entry.Dimensions);
        Assert.Equal([("tile", true), ("column", false), ("table", false)], entry.Presentations.Select(p => (p.Key, p.IsDefault)));
    }

    [Fact]
    public void The_metric_reads_the_trip_table_for_its_data_through() =>
        Assert.Equal([DataThroughSource.TripDetail], MetricDataThrough.SourcesFor("open_negotiations", ServiceLineFilter.Both));
}
