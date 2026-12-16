using System.Security.Claims;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;
using static Prism.Api.Metrics.MetricEndpointSupport;

namespace Prism.Api.Metrics;

internal static class OpenNegotiationsEndpoints
{
    public static void Map(RouteGroupBuilder group) =>
        group.MapGet("/open-negotiations", Route)
            .WithName("GetOpenNegotiations")
            .WithSummary("IDR and open negotiations by configured group")
            .WithDescription(
                "Claims in the configured negotiation groups (`OpenNegotiations:Groups`) on the newest trip load: one row per group that has claims, with the group in `track` (`key` and display `name`), `claims` and `balanceDue` (USD, positive balances only, so a credit never reduces it). "
                + "A group is either a whole track or one step of a track (`track > step`); its name is the track name for a whole track and the step name for a step, followed by its track in parentheses (`Step (Track)`) when the step name would repeat another group's name; names always come from configuration. "
                + "A claim is in a group when its track name, cleaned and trimmed, equals the group's track ignoring case and, for a step group, its step name equals the group's step the same way. A track not configured, or a step of it not configured, is not counted. "
                + "Each claim has one current track and step and a whole track and its steps are never configured together, so rows never overlap, and `total` is computed from the rows. "
                + "Rows are ordered by `claims`, highest first. A Provider with no claims in any configured group has no rows and a zero total. The figures are what is open now, so no period applies. "
                + "`serviceLine` is `all` (default), `air` or `ground`. `division` limits the figures to one Reporting Division, using a `key` from the divisions route; an unknown key is a 400. "
                + "Each row's `links` holds a `claims` link to the group's claim list, issued only to a caller with the claims permission; without it `links` is empty. "
                + "Aggregates only: no patient, claim or payer detail. Returns 404 when the Provider is not one the caller may read in full.")
            .Produces<OpenNegotiationsResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

    public static async Task<IResult> Route(
        [AsParameters] OpenNegotiationsRequest request,
        ClaimsPrincipal user,
        ProviderAccess access,
        IOpenNegotiationsMetric metric,
        CancellationToken cancellationToken)
    {
        if (await access.ResolveAggregateAsync(user, request.ProviderId, cancellationToken) is not { } id)
        {
            return Results.NotFound();
        }

        MetricCatalogEntry entry = MetricCatalog.Find(IOpenNegotiationsMetric.Definition.Key)!;
        if (ResolveServiceLine(entry, request.ServiceLine, ServiceLineFilter.Both, out ServiceLineFilter filter) is { } invalidLine)
        {
            return invalidLine;
        }

        DivisionSelection selection = await access.ResolveDivisionAsync(id, request.Division, cancellationToken);
        if (selection.Error is { } divisionError)
        {
            return Invalid("division", divisionError);
        }

        ReportingDivision? division = selection.Division;
        string? through = await access.DataThroughAsync(id, IOpenNegotiationsMetric.Definition.Key, filter, cancellationToken);
        OpenNegotiations result = await metric.GetOpenNegotiationsAsync(id, filter, division, cancellationToken);
        OpenNegotiationsResponse response = new(
            MetricOf(result.Metric),
            request.ProviderId,
            ServiceLineName(result.ServiceLine),
            [.. result.Rows.Select(row => RowOf(row, user, request.ProviderId, filter, division))],
            new OpenNegotiationsTotalResponse(result.TotalClaims, result.TotalBalanceDue));
        return Results.Ok(response with { DataThrough = through, Division = division?.Key, DivisionName = division?.Name });
    }

    private static OpenNegotiationsRowResponse RowOf(OpenNegotiationsRow row, ClaimsPrincipal user, string routeProviderId, ServiceLineFilter serviceLine, ReportingDivision? division)
    {
        LinkResponse? claims = DrillLinkBuilder.NegotiationsLink(user, routeProviderId, new NegotiationsLinkTarget(row.Group.Key, serviceLine, division?.Key), row.Group.Name);
        return new OpenNegotiationsRowResponse(new NegotiationTrackResponse(row.Group.Key, row.Group.Name), row.Claims, row.BalanceDue)
        {
            Links = claims is null ? [] : [claims],
        };
    }
}

internal readonly record struct OpenNegotiationsRequest(
    string ProviderId,
    string? ServiceLine,
    string? Division);

public sealed record OpenNegotiationsResponse(
    MetricResponse Metric,
    string ProviderId,
    string ServiceLine,
    IReadOnlyList<OpenNegotiationsRowResponse> Rows,
    OpenNegotiationsTotalResponse Total)
{
    public string? DataThrough { get; init; }

    public string? Division { get; init; }

    public string? DivisionName { get; init; }
}

public sealed record NegotiationTrackResponse(string Key, string Name);

public sealed record OpenNegotiationsRowResponse(NegotiationTrackResponse Track, int Claims, decimal BalanceDue)
{
    public IReadOnlyList<LinkResponse> Links { get; init; } = [];
}

public sealed record OpenNegotiationsTotalResponse(int Claims, decimal BalanceDue);
