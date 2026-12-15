using Prism.Application.Metrics;
using Prism.Infrastructure.Metrics;

namespace Prism.Api.Metrics;

public sealed class OpenNegotiationsModule : IMetricModule
{
    public string MetricKey => IOpenNegotiationsMetric.Definition.Key;

    public int RouteOrder => 19;

    public void AddServices(IServiceCollection services) =>
        services.AddCachedMetric<IOpenNegotiationsMetric, OpenNegotiationsMetric, CachedOpenNegotiationsMetric>();

    public void MapRoutes(RouteGroupBuilder group) => OpenNegotiationsEndpoints.Map(group);
}
