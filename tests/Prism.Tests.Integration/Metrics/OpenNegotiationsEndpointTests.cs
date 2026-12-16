using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Prism.Application.Auth;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;
using Prism.Tests.Integration.Auth;

namespace Prism.Tests.Integration.Metrics;

[Collection(LogCaptureGroup.Name)]
public sealed class OpenNegotiationsEndpointTests : IDisposable
{
    private const string Route = "/api/v1/providers/100/metrics/net-collections/open-negotiations";
    private const string Marker = "ZZ-MARKER-ZZ";

    private readonly FakeMetric fake = new();
    private readonly FakeDivisionDirectory directory = new();
    private readonly AuthTestFactory factory;

    public OpenNegotiationsEndpointTests()
    {
        factory = new AuthTestFactory(configureServices: services =>
        {
            services.RemoveAll<IOpenNegotiationsMetric>();
            services.AddSingleton<IOpenNegotiationsMetric>(fake);
            services.RemoveAll<IProviderDivisionDirectory>();
            services.AddSingleton<IProviderDivisionDirectory>(directory);
            services.RemoveAll<IDataThroughReader>();
            services.AddSingleton<IDataThroughReader>(new FakeDataThrough());
        });
        factory.Directory.Providers.Clear();
        factory.Directory.Providers.AddRange([new ProviderScope("100", "Mercy Air", []), new ProviderScope("200", "Limited", ["9"])]);
    }

    public void Dispose() => factory.Dispose();

    private async Task<(HttpStatusCode Status, string Text)> GetRawAsync(string url, params string[] permissions)
    {
        using CookieClient client = factory.NewSignedInClient(permissions);
        using HttpResponseMessage response = await client.GetAsync(url);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_valid_request_is_a_200_with_rows_total_and_the_context_badge_fields()
    {
        using CookieClient client = factory.NewSignedInClient();
        using HttpResponseMessage response = await client.GetAsync($"{Route}?serviceLine=air&division=rotor-base");
        JsonElement body = JsonElement.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl is { NoCache: true, Private: true });
        Assert.NotNull(response.Headers.ETag);
        Assert.Equal("open_negotiations", body.GetProperty("metric").GetProperty("key").GetString());
        Assert.Equal(("100", "air", "2026-11-21", "rotor-base", "Mercy Flights - Rotor"), (body.GetProperty("providerId").GetString(), body.GetProperty("serviceLine").GetString(), body.GetProperty("dataThrough").GetString(), body.GetProperty("division").GetString(), body.GetProperty("divisionName").GetString()));
        JsonElement first = body.GetProperty("rows")[0];
        Assert.Equal(("commercial-ins-review-appeal", "Commercial Ins Review/Appeal", 3, 150m), (first.GetProperty("track").GetProperty("key").GetString(), first.GetProperty("track").GetProperty("name").GetString(), first.GetProperty("claims").GetInt32(), first.GetProperty("balanceDue").GetDecimal()));
        Assert.Equal((100, ServiceLineFilter.Air, "Mercy Flights - Rotor"), fake.Last);
    }

    [Fact]
    public async Task With_the_claims_permission_each_row_links_to_its_claim_list_with_the_filters_in_effect()
    {
        (HttpStatusCode status, string text) = await GetRawAsync($"{Route}?serviceLine=air&division=rotor-base", Permissions.App, Permissions.DashboardView, Permissions.ClaimsView);
        JsonElement[] rows = [.. JsonElement.Parse(text).GetProperty("rows").EnumerateArray()];

        Assert.Equal(HttpStatusCode.OK, status);
        JsonElement link = Assert.Single(rows[0].GetProperty("links").EnumerateArray());
        Assert.Equal(
            ("claims", "/api/v1/providers/100/claims/attention/open_negotiations?track=commercial-ins-review-appeal&serviceLine=air&division=rotor-base", "IDR and open negotiations: Commercial Ins Review/Appeal"),
            (link.GetProperty("rel").GetString(), link.GetProperty("href").GetString(), link.GetProperty("title").GetString()));
        Assert.Equal("/api/v1/providers/100/claims/attention/open_negotiations?track=second-level-appeal&serviceLine=air&division=rotor-base", Assert.Single(rows[1].GetProperty("links").EnumerateArray()).GetProperty("href").GetString());
    }

    [Fact]
    public async Task Without_the_claims_permission_the_rows_have_their_figures_and_no_links()
    {
        (HttpStatusCode status, string text) = await GetRawAsync(Route, Permissions.App, Permissions.DashboardView);
        JsonElement[] rows = [.. JsonElement.Parse(text).GetProperty("rows").EnumerateArray()];

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(2, rows.Length);
        Assert.All(rows, row => Assert.Equal(0, row.GetProperty("links").GetArrayLength()));
        Assert.Equal(3, rows[0].GetProperty("claims").GetInt32());
        Assert.DoesNotContain("claims/attention", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_rows_in_the_response_add_up_to_its_total()
    {
        (HttpStatusCode status, string text) = await GetRawAsync(Route);
        JsonElement body = JsonElement.Parse(text);
        JsonElement[] rows = [.. body.GetProperty("rows").EnumerateArray()];

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(2, rows.Length);
        Assert.Equal(body.GetProperty("total").GetProperty("claims").GetInt32(), rows.Sum(r => r.GetProperty("claims").GetInt32()));
        Assert.Equal(body.GetProperty("total").GetProperty("balanceDue").GetDecimal(), rows.Sum(r => r.GetProperty("balanceDue").GetDecimal()));
    }

    [Fact]
    public async Task Without_parameters_every_service_line_and_division_is_used_and_a_period_is_ignored()
    {
        (HttpStatusCode status, string text) = await GetRawAsync($"{Route}?period=202610");
        JsonElement body = JsonElement.Parse(text);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("all", body.GetProperty("serviceLine").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("division").ValueKind);
        Assert.False(body.TryGetProperty("period", out _));
        Assert.Equal((100, ServiceLineFilter.Both, (string?)null), fake.Last);
    }

    [Fact]
    public async Task With_no_claims_in_any_track_the_rows_are_empty_and_the_total_is_zero()
    {
        fake.Empty = true;

        (HttpStatusCode status, string text) = await GetRawAsync(Route);
        JsonElement body = JsonElement.Parse(text);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(0, body.GetProperty("rows").GetArrayLength());
        Assert.Equal((0, 0m), (body.GetProperty("total").GetProperty("claims").GetInt32(), body.GetProperty("total").GetProperty("balanceDue").GetDecimal()));
    }

    [Theory]
    [InlineData("serviceLine=1")]
    [InlineData("serviceLine=Air,Ground")]
    [InlineData("serviceLine=ZZ-MARKER-ZZ")]
    [InlineData("division=ZZ-MARKER-ZZ")]
    [InlineData("division=Mercy%20Flights%20-%20Rotor")]
    [InlineData("division=x%27%20OR%20%271%27%3D%271")]
    [InlineData("division=unknown-base")]
    [InlineData("division=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task A_bad_parameter_is_a_400_problem_that_echoes_no_value_and_no_figure_is_read(string query)
    {
        (HttpStatusCode status, string text) = await GetRawAsync($"{Route}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("errors", text, StringComparison.Ordinal);
        string value = Uri.UnescapeDataString(query[(query.IndexOf('=', StringComparison.Ordinal) + 1)..]);
        if (value.Length >= 8)
        {
            Assert.DoesNotContain(value.Length > 30 ? value[..30] : value, text, StringComparison.Ordinal);
        }

        Assert.Equal(0, fake.Calls);
    }

    [Theory]
    [InlineData("101")]
    [InlineData("999")]
    public async Task A_user_asking_for_another_providers_figures_is_a_404_and_nothing_is_read(string provider)
    {
        (HttpStatusCode status, _) = await GetRawAsync($"/api/v1/providers/{provider}/metrics/net-collections/open-negotiations?division=rotor-base");

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal(0, fake.Calls);
        Assert.Empty(directory.Lookups);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?division=fixed-base")]
    public async Task A_facility_restricted_user_is_a_404_and_nothing_is_read(string query)
    {
        (HttpStatusCode status, _) = await GetRawAsync($"/api/v1/providers/200/metrics/net-collections/open-negotiations{query}");

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Equal(0, fake.Calls);
        Assert.Empty(directory.Lookups);
    }

    [Fact]
    public async Task The_route_needs_a_session_and_the_dashboard_permission()
    {
        (HttpStatusCode limited, _) = await GetRawAsync(Route, Permissions.App);
        using CookieClient anonymous = factory.NewClient();
        using HttpResponseMessage unauthenticated = await anonymous.GetAsync(Route);

        Assert.Equal(HttpStatusCode.Forbidden, limited);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        Assert.Equal(0, fake.Calls);
    }

    [Fact]
    public async Task A_warehouse_outage_is_a_503_that_says_nothing_about_why()
    {
        fake.Failure = new WarehouseUnavailableException(new InvalidOperationException("Host=secret.internal Password=hunter2 " + Marker));

        (HttpStatusCode status, string text) = await GetRawAsync(Route);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.DoesNotContain("hunter2", text, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Text.Contains(Marker, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Neither_track_text_nor_a_rejected_value_reaches_the_logs()
    {
        fake.Name = Marker + "-TRACK";

        (HttpStatusCode ok, string okText) = await GetRawAsync(Route);
        (HttpStatusCode bad, _) = await GetRawAsync($"{Route}?serviceLine={Marker}&division={Marker}");
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, ok);
        Assert.Equal(HttpStatusCode.BadRequest, bad);
        Assert.Contains(Marker + "-TRACK", okText, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Text.Contains(Marker, StringComparison.Ordinal));
    }

    private sealed class FakeMetric : IOpenNegotiationsMetric
    {
        private int calls;

        public int Calls => Volatile.Read(ref calls);

        public (int ProviderId, ServiceLineFilter Line, string? Division) Last { get; private set; }

        public bool Empty { get; set; }

        public string Name { get; set; } = "Commercial Ins Review/Appeal";

        public Exception? Failure { get; set; }

        public Task<OpenNegotiations> GetOpenNegotiationsAsync(int providerId, ServiceLineFilter serviceLine, ReportingDivision? division, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            Last = (providerId, serviceLine, division?.Name);
            if (Failure is not null)
            {
                return Task.FromException<OpenNegotiations>(Failure);
            }

            OpenNegotiationsRow[] rows = Empty
                ? []
                : [new(new NegotiationGroup("commercial-ins-review-appeal", Name, "Commercial Ins Review/Appeal", null), 3, 150m), new(NegotiationGroup.From("Second Level Appeal"), 1, 20.25m)];
            return Task.FromResult(new OpenNegotiations(IOpenNegotiationsMetric.Definition, serviceLine, rows));
        }
    }

    private sealed class FakeDataThrough : IDataThroughReader
    {
        public Task<DateOnly?> GetAsync(int providerId, IReadOnlyList<DataThroughSource> sources, CancellationToken cancellationToken) =>
            Task.FromResult<DateOnly?>(new DateOnly(2026, 11, 21));
    }
}
