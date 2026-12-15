using Microsoft.Extensions.Options;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;
using Prism.Infrastructure.Metrics;
using Prism.Infrastructure.Warehouse;

namespace Prism.Tests.Metrics;

public sealed class OpenNegotiationsTests
{
    internal const string DefaultGroups =
        "IDR Claim Processing > Open Negotiation Submitted; IDR Claim Processing > Notice of Offer Received; IDR Claim Processing > Pending IDR Submission; "
        + "IDR Claim Processing > IDR Submitted; IDR Claim Processing > Determination Made - Paid; IDR Claim Processing > Determination Made - No Pay; "
        + "IDR Claim Processing > Promise Pay - Letter sent; IDR Claim Processing > Claim on Hold; IDR Claim Processing > Account Review; Balance Billing Appeal";

    private static OpenNegotiationsOptions With(params string[] groups) => new() { Groups = string.Join(OpenNegotiationsOptions.Separator, groups) };

    [Theory]
    [InlineData("Commercial Ins Review/Appeal", "commercial-ins-review-appeal")]
    [InlineData("MCR 1st Level Appeal Letter", "mcr-1st-level-appeal-letter")]
    [InlineData("  Pend for Priority Appeal  ", "pend-for-priority-appeal")]
    [InlineData("GA  Comm--Ins / Review", "ga-comm-ins-review")]
    [InlineData("(Second) Level Appeal!", "second-level-appeal")]
    [InlineData("Determination -- Made - - Paid", "determination-made-paid")]
    public void A_key_is_a_lowercase_slug_of_its_name(string name, string key) =>
        Assert.Equal(key, NegotiationGroup.KeyFor(name));

    [Fact]
    public void A_whole_track_entry_is_named_after_its_trimmed_track() =>
        Assert.Equal(new NegotiationGroup("balance-billing-appeal", "Balance Billing Appeal", "Balance Billing Appeal", null), NegotiationGroup.From("  Balance Billing Appeal "));

    [Fact]
    public void A_step_entry_is_named_after_its_step_and_keyed_by_track_and_step() =>
        Assert.Equal(
            new NegotiationGroup("idr-claim-processing--determination-made-no-pay", "Determination Made - No Pay", "IDR Claim Processing", "Determination Made - No Pay"),
            NegotiationGroup.From(" IDR Claim Processing  >  Determination Made - No Pay "));

    [Fact]
    public void A_whole_track_group_matches_any_step() =>
        Assert.Equal(("balance billing appeal", ""), (NegotiationGroup.From("Balance Billing Appeal").TrackMatch, NegotiationGroup.From("Balance Billing Appeal").StepMatch));

    [Fact]
    public void A_step_group_matches_its_cleaned_track_and_step() =>
        Assert.Equal(("idr claim processing", "idr submitted"), (NegotiationGroup.From("IDR  Claim Processing > IDR Submitted").TrackMatch, NegotiationGroup.From("IDR Claim Processing > IDR Submitted").StepMatch));

    [Fact]
    public void The_match_name_is_lowercased_with_whitespace_and_control_characters_collapsed_like_the_sql_does() =>
        Assert.Equal("ga comm ins review/appeal", NegotiationGroup.MatchNameFor("  GA \t Comm\aIns  Review/Appeal  "));

    [Fact]
    public void The_default_groups_are_valid() =>
        Assert.Empty(new OpenNegotiationsOptions { Groups = DefaultGroups }.Failures());

    [Fact]
    public void The_default_groups_are_nine_idr_steps_and_one_whole_track()
    {
        IReadOnlyList<NegotiationGroup> groups = new OpenNegotiationsOptions { Groups = DefaultGroups }.Configured();

        Assert.Equal(10, groups.Count);
        Assert.Equal(9, groups.Count(group => group.Track == "IDR Claim Processing" && group.Step is not null));
        Assert.Equal(("Balance Billing Appeal", null), (groups[^1].Name, groups[^1].Step));
    }

    [Fact]
    public void The_default_step_groups_keep_their_plain_step_names() =>
        Assert.All(new OpenNegotiationsOptions { Groups = DefaultGroups }.Configured().Where(group => group.Step is not null), group => Assert.Equal(group.Step, group.Name));

    [Fact]
    public void The_longest_key_fits_the_key_bound()
    {
        NegotiationGroup group = With($"{new string('a', OpenNegotiationsOptions.MaxNameLength)} > {new string('b', OpenNegotiationsOptions.MaxNameLength)}").Configured().Single();

        Assert.Equal(OpenNegotiationsOptions.MaxKeyLength, group.Key.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ; ;; ")]
    public void An_empty_list_fails(string groups) =>
        Assert.Single(new OpenNegotiationsOptions { Groups = groups }.Failures());

    [Fact]
    public void The_list_is_split_on_semicolons_trimmed_and_empty_segments_are_dropped() =>
        Assert.Equal(["Second Level Appeal", "IDR Claim Processing > IDR Submitted"], new OpenNegotiationsOptions { Groups = " Second Level Appeal ;; ;IDR Claim Processing > IDR Submitted; " }.Entries());

    [Fact]
    public void A_list_over_the_length_cap_fails_without_echoing_it()
    {
        string groups = new('z', OpenNegotiationsOptions.MaxGroupsLength + 1);

        IReadOnlyList<string> failures = new OpenNegotiationsOptions { Groups = groups }.Failures();

        Assert.Single(failures);
        Assert.DoesNotContain("zzzz", failures[0], StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_over_the_length_cap_configures_no_group() =>
        Assert.Empty(new OpenNegotiationsOptions { Groups = new string('z', OpenNegotiationsOptions.MaxGroupsLength + 1) }.Configured());

    [Fact]
    public void An_invalid_list_configures_no_group() =>
        Assert.Empty(With("Balance Billing Appeal", "Balance Billing Appeal > Sent").Configured());

    [Fact]
    public void Fifty_full_length_step_groups_fit_the_length_cap()
    {
        string groups = string.Join("; ", Enumerable.Range(1, OpenNegotiationsOptions.MaxGroups).Select(i => $"{new string('t', OpenNegotiationsOptions.MaxNameLength - 2)}{i:00} > {new string('s', OpenNegotiationsOptions.MaxNameLength - 2)}{i:00}"));

        Assert.Empty(new OpenNegotiationsOptions { Groups = groups }.Failures());
    }

    [Fact]
    public async Task A_different_group_list_never_shares_a_cache_entry()
    {
        var cache = new RecordingCache();
        var first = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With("Second Level Appeal")));
        var second = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With("Second Level Appeal", "Medicaid Review/Appeal")));
        var renamed = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With("SECOND LEVEL APPEAL")));
        var same = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With(" Second Level Appeal ")));
        var step = new CachedOpenNegotiationsMetric(new EmptyMetric(), cache, Options.Create(With("Second Level Appeal > Sent")));

        foreach (CachedOpenNegotiationsMetric metric in new[] { first, second, renamed, same, step })
        {
            _ = await metric.GetOpenNegotiationsAsync(2026, ServiceLineFilter.Both, null, TestContext.Current.CancellationToken);
        }

        Assert.Equal(4, cache.Parameters.Distinct(StringComparer.Ordinal).Count());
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
    public void Fifty_groups_pass() =>
        Assert.Empty(With([.. Enumerable.Range(1, OpenNegotiationsOptions.MaxGroups).Select(i => $"Track {i}")]).Failures());

    [Fact]
    public void Fifty_one_groups_fail() =>
        Assert.Single(With([.. Enumerable.Range(1, OpenNegotiationsOptions.MaxGroups + 1).Select(i => $"Track {i}")]).Failures());

    [Fact]
    public void A_track_and_a_step_of_32_characters_pass() =>
        Assert.Empty(With($"{new string('a', OpenNegotiationsOptions.MaxNameLength)} > {new string('b', OpenNegotiationsOptions.MaxNameLength)}").Failures());

    [Theory]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("IDR Claim Processing > aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("Review\aAppeal")]
    [InlineData("IDR Claim Processing > Sent\aLetter")]
    [InlineData("///")]
    [InlineData("IDR Claim Processing > ///")]
    [InlineData("Révision Appeal")]
    [InlineData("IDR Claim Processing > Révision")]
    [InlineData("IDR Claim Processing > IDR > Submitted")]
    [InlineData("IDR Claim Processing >")]
    [InlineData("> IDR Submitted")]
    [InlineData(">")]
    public void An_entry_that_is_too_long_has_a_control_character_non_ascii_no_letter_or_digit_or_a_bad_step_separator_fails(string entry) =>
        Assert.Single(With("Second Level Appeal", entry).Failures());

    [Theory]
    [InlineData("Second Level Appeal", "second level appeal ")]
    [InlineData("Review/Appeal", "Review-Appeal")]
    [InlineData("IDR Claim Processing > IDR Submitted", "idr claim processing>idr  submitted")]
    public void Entries_that_would_share_a_key_fail(string first, string second) =>
        Assert.Single(With(first, second).Failures());

    [Theory]
    [InlineData("IDR Claim Processing", "IDR Claim Processing > IDR Submitted")]
    [InlineData("IDR Claim Processing > IDR Submitted", "idr claim processing")]
    public void A_whole_track_and_a_step_of_the_same_track_fail_because_their_rows_would_overlap(string first, string second) =>
        Assert.Single(With(first, second).Failures());

    [Fact]
    public void Steps_of_one_track_and_other_whole_tracks_pass() =>
        Assert.Empty(With("IDR Claim Processing > IDR Submitted", "IDR Claim Processing > Claim on Hold", "Balance Billing Appeal", "Other Track > Sent").Failures());

    [Fact]
    public void The_same_step_name_in_two_tracks_starts_and_names_each_step_with_its_track()
    {
        OpenNegotiationsOptions options = With("IDR Claim Processing > Account Review", "Balance Billing Appeal > ACCOUNT  review", "IDR Claim Processing > IDR Submitted");

        Assert.Empty(options.Failures());
        Assert.Equal(
            [("idr-claim-processing--account-review", "Account Review (IDR Claim Processing)"), ("balance-billing-appeal--account-review", "ACCOUNT  review (Balance Billing Appeal)"), ("idr-claim-processing--idr-submitted", "IDR Submitted")],
            options.Configured().Select(group => (group.Key, group.Name)));
    }

    [Fact]
    public void A_step_named_like_a_whole_track_starts_and_names_the_step_with_its_track()
    {
        OpenNegotiationsOptions options = With("Account Review", "IDR Claim Processing > Account Review");

        Assert.Empty(options.Failures());
        Assert.Equal(["Account Review", "Account Review (IDR Claim Processing)"], options.Configured().Select(group => group.Name));
    }

    [Theory]
    [InlineData("Determination Made > Paid", "Determination > Made Paid")]
    [InlineData("A B C", "A B > C")]
    public void Entries_whose_track_and_step_words_split_differently_get_different_keys(string first, string second)
    {
        OpenNegotiationsOptions options = With(first, second);

        Assert.Empty(options.Failures());
        Assert.Equal(2, options.Configured().Select(group => group.Key).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_failure_messages_name_the_setting_and_never_a_configured_name()
    {
        IReadOnlyList<string> failures = With("Secret Track Name", "SECRET TRACK NAME", "Secret Track Name > Secret Step").Failures();

        Assert.Equal(2, failures.Count);
        Assert.All(failures, failure => Assert.Contains("OpenNegotiations:Groups", failure, StringComparison.Ordinal));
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
    public void The_query_uses_the_shared_group_predicate_the_newest_load_the_service_line_and_the_division()
    {
        string sql = OpenNegotiationsMetric.OpenNegotiationsSql;

        Assert.Contains(NegotiationSql.GroupJoin, sql, StringComparison.Ordinal);
        Assert.Contains(TripSql.LatestLoad, sql, StringComparison.Ordinal);
        Assert.Contains(TripSql.ServiceLine, sql, StringComparison.Ordinal);
        Assert.Contains(DivisionSql.Filter, sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_group_predicate_matches_the_track_and_either_any_step_or_the_groups_step()
    {
        string join = NegotiationSql.GroupJoin;

        Assert.Contains("negotiation_group.group_track = negotiation_claim.claim_track", join, StringComparison.Ordinal);
        Assert.Contains("(negotiation_group.group_step = '' OR negotiation_group.group_step = negotiation_claim.claim_step)", join, StringComparison.Ordinal);
    }

    [Fact]
    public void Track_and_step_text_is_cleaned_once_per_claim_in_a_materialized_scope_not_in_the_join()
    {
        string scoped = NegotiationSql.ScopedClaims;

        Assert.StartsWith("negotiation_claim AS MATERIALIZED (", scoped, StringComparison.Ordinal);
        Assert.Contains(NegotiationSql.TrackMatch + " AS claim_track", scoped, StringComparison.Ordinal);
        Assert.Contains(NegotiationSql.StepMatch + " AS claim_step", scoped, StringComparison.Ordinal);
        Assert.Contains("WHERE " + NegotiationSql.Scope, scoped, StringComparison.Ordinal);
        Assert.DoesNotContain("regexp_replace", NegotiationSql.GroupJoin, StringComparison.Ordinal);
    }

    [Fact]
    public void The_metric_and_the_claim_list_share_the_scope_and_the_group_join()
    {
        Assert.Contains("WITH " + NegotiationSql.ScopedClaims, OpenNegotiationsMetric.OpenNegotiationsSql, StringComparison.Ordinal);
        Assert.Contains("WITH " + NegotiationSql.ScopedClaims + ",", OpenNegotiationClaimsReader.ClaimsSql, StringComparison.Ordinal);
        Assert.Contains("FROM negotiation_claim\n" + NegotiationSql.GroupJoin, OpenNegotiationsMetric.OpenNegotiationsSql.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains(NegotiationSql.GroupJoin, OpenNegotiationClaimsReader.ClaimsSql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_scope_keeps_only_claims_in_a_configured_track_and_carries_only_the_key_the_owed_balance_and_the_match_columns()
    {
        string scoped = NegotiationSql.ScopedClaims;

        Assert.EndsWith("WHERE " + NegotiationSql.Scope + " AND " + NegotiationSql.TrackMatch + " = ANY(CAST(@group_tracks AS text[])))", scoped, StringComparison.Ordinal);
        Assert.StartsWith("negotiation_claim AS MATERIALIZED (SELECT encounter_id, " + ClaimAttentionSql.OwedBalance + " AS owed, " + NegotiationSql.TrackMatch + " AS claim_track, " + NegotiationSql.StepMatch + " AS claim_step FROM ", scoped, StringComparison.Ordinal);
    }

    [Fact]
    public void The_claim_list_cleans_its_display_columns_only_after_the_group_join_on_the_matched_claims()
    {
        string sql = OpenNegotiationClaimsReader.ClaimsSql;
        int joined = sql.IndexOf(NegotiationSql.GroupJoin, StringComparison.Ordinal);

        Assert.DoesNotContain("prim_pay", NegotiationSql.ScopedClaims, StringComparison.Ordinal);
        Assert.True(sql.IndexOf("left(prim_pay, 2000)", StringComparison.Ordinal) > joined);
        Assert.True(sql.IndexOf("left(step, 2000)", StringComparison.Ordinal) > joined);
        Assert.Contains("FROM matched\n    JOIN " + ClaimAttentionSql.Table + " AS claim_source ON claim_source.encounter_id = matched.encounter_id AND " + NegotiationSql.Scope, sql.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("track")]
    [InlineData("step")]
    public void Track_and_step_text_is_bounded_and_control_characters_are_collapsed_the_same_way_in_sql(string column)
    {
        string clean = column == "track" ? NegotiationSql.TrackMatch : NegotiationSql.StepMatch;

        Assert.Equal(NegotiationSql.TrackMatch.Replace("(track,", $"({column},", StringComparison.Ordinal), clean);
        Assert.Contains($"left(COALESCE({column}, ''), 2000)", clean, StringComparison.Ordinal);
        Assert.Contains("[[:cntrl:][:space:]]+", clean, StringComparison.Ordinal);
        Assert.Contains(", 120)", clean, StringComparison.Ordinal);
    }

    [Fact]
    public void The_query_selects_no_patient_claim_or_payer_column()
    {
        string[] forbidden = ["patient", "first_name", "last_name", "birth", "dob", "ssn", "address", "prim_pay", "run_number", "denial_reason"];

        string sql = OpenNegotiationsMetric.OpenNegotiationsSql;

        Assert.All(forbidden, word => Assert.DoesNotContain(word, sql, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_query_returns_the_group_position_never_warehouse_track_or_step_text() =>
        Assert.Contains("\nSELECT negotiation_group.group_position, COUNT(*) AS claims, COALESCE(SUM(negotiation_claim.owed), 0) AS balance_due\nFROM negotiation_claim", OpenNegotiationsMetric.OpenNegotiationsSql.ReplaceLineEndings("\n"), StringComparison.Ordinal);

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
