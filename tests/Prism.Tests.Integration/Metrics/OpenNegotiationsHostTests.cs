using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Prism.Api.Metrics;
using Prism.Application.Auth;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;
using Prism.Tests.Integration.Auth;
using Prism.Tests.Integration.Persistence;
using static Prism.Tests.Integration.Metrics.OpenNegotiationsMetricTests;

namespace Prism.Tests.Integration.Metrics;

[Collection(LogCaptureGroup.Name)]
public sealed class OpenNegotiationsHostTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private const string Route = "/api/v1/providers/100/metrics/net-collections/open-negotiations";

    private async Task<AuthTestFactory> NewFactoryAsync(IReadOnlyDictionary<string, string?>? settings = null)
    {
        Seed[] rows =
        [
            new(1, "IDR Claim Processing", 100m, Step: "IDR Submitted"),
            new(2, "Balance Billing Appeal", 40m),
            new(3, "Second Level Appeal", 40m),
            new(4, "IDR Claim Processing " + PhiMarker, 900m, Step: "IDR Submitted"),
            new(5, PhiMarker + "\a\r\n", 900m),
            new(6, new string('x', 5000) + PhiMarker, 900m),
            new(7, "IDR Claim Processing", 900m, Step: "IDR Submitted " + PhiMarker),
            new(8, "IDR Claim Processing", 900m, Step: new string('x', 5000) + PhiMarker),
        ];
        IWarehouse warehouse = await SeedAsync(postgres, rows, TestContext.Current.CancellationToken);
        var factory = new AuthTestFactory(settings: settings, configureServices: services =>
        {
            services.RemoveAll<IWarehouse>();
            services.AddSingleton(warehouse);
            services.RemoveAll<IWarehouseProviderResolver>();
            services.AddSingleton<IWarehouseProviderResolver>(new FakeProviderResolver(new Dictionary<int, int> { [100] = 2026 }));
            services.RemoveAll<IProviderDivisionDirectory>();
            services.AddSingleton<IProviderDivisionDirectory>(new FakeDivisionDirectory());
        });
        factory.Directory.Providers.Clear();
        factory.Directory.Providers.Add(new ProviderScope("100", "Mercy Air", []));
        return factory;
    }

    [Fact]
    public async Task The_host_binds_the_placeholder_groups_from_base_settings()
    {
        using AuthTestFactory factory = await NewFactoryAsync();

        OpenNegotiationsOptions options = factory.Services.GetRequiredService<IOptions<OpenNegotiationsOptions>>().Value;

        IReadOnlyList<NegotiationGroup> groups = options.Configured();
        Assert.Equal(10, groups.Count);
        Assert.Equal(("idr-claim-processing--open-negotiation-submitted", "Open Negotiation Submitted", "IDR Claim Processing"), (groups[0].Key, groups[0].Name, groups[0].Track));
        Assert.Equal(("balance-billing-appeal", "Balance Billing Appeal", null), (groups[^1].Key, groups[^1].Name, groups[^1].Step));
        Assert.Empty(options.Failures());
    }

    [Fact]
    public async Task A_shorter_group_list_layered_over_the_base_settings_replaces_it_entirely()
    {
        using AuthTestFactory factory = await NewFactoryAsync(new Dictionary<string, string?> { ["OpenNegotiations:Groups"] = "Second Level Appeal;Medicaid Review/Appeal;Facility Appeal" });

        OpenNegotiationsOptions options = factory.Services.GetRequiredService<IOptions<OpenNegotiationsOptions>>().Value;

        Assert.Equal(["Second Level Appeal", "Medicaid Review/Appeal", "Facility Appeal"], options.Entries());
    }

    [Fact]
    public async Task With_a_shorter_list_a_group_removed_from_the_base_list_is_no_longer_counted()
    {
        using AuthTestFactory factory = await NewFactoryAsync(new Dictionary<string, string?> { ["OpenNegotiations:Groups"] = "Second Level Appeal" });
        using CookieClient client = factory.NewSignedInClient();

        using HttpResponseMessage response = await client.GetAsync(Route);
        string text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("second-level-appeal", text, StringComparison.Ordinal);
        Assert.DoesNotContain("commercial-ins-review-appeal", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Track_and_step_text_with_phi_markers_reaches_neither_the_response_nor_the_logs()
    {
        using AuthTestFactory factory = await NewFactoryAsync();
        using CookieClient client = factory.NewSignedInClient();

        using HttpResponseMessage response = await client.GetAsync(Route);
        string text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("idr-claim-processing--idr-submitted", text, StringComparison.Ordinal);
        Assert.Contains("balance-billing-appeal", text, StringComparison.Ordinal);
        Assert.DoesNotContain("second-level-appeal", text, StringComparison.Ordinal);
        Assert.DoesNotContain(PhiMarker, text, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Text.Contains(PhiMarker, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_host_refuses_to_start_with_no_group_list()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Services.AddPrismMetrics();
        await using WebApplication app = builder.Build();

        OptionsValidationException ex = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(ex.Failures, failure => failure.Contains("OpenNegotiations:Groups", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_host_refuses_to_start_with_a_track_name_over_32_characters()
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["OpenNegotiations:Groups"] = "Second Level Appeal;" + new string('a', 33) });
        builder.Services.AddPrismMetrics();
        await using WebApplication app = builder.Build();

        OptionsValidationException ex = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(ex.Failures, failure => failure.Contains("OpenNegotiations:Groups", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("IDR Claim Processing; IDR Claim Processing > IDR Submitted")]
    [InlineData("IDR Claim Processing > IDR Submitted > Paid")]
    [InlineData("IDR Claim Processing > aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task The_host_refuses_to_start_with_overlapping_or_malformed_groups(string groups)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["OpenNegotiations:Groups"] = groups });
        builder.Services.AddPrismMetrics();
        await using WebApplication app = builder.Build();

        OptionsValidationException ex = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(ex.Failures, failure => failure.Contains("OpenNegotiations:Groups", StringComparison.Ordinal));
        Assert.DoesNotContain(ex.Failures, failure => failure.Contains("IDR", StringComparison.Ordinal));
    }
}
