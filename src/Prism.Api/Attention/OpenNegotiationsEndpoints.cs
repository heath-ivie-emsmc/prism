using System.Globalization;
using System.IO.Pipelines;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Prism.Api.Metrics;
using Prism.Application;
using Prism.Application.Attention;
using Prism.Application.Audit;
using Prism.Application.Export;
using Prism.Application.Metrics;
using Prism.Application.Warehouse;

namespace Prism.Api.Attention;

internal static class OpenNegotiationsEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.MapGet($"/{AttentionCatalog.OpenNegotiations}", Claims)
            .WithName("GetOpenNegotiationClaims")
            .WithSummary("The claims in one negotiation group, on the newest load")
            .WithDescription(
                "The open negotiations Attention Check, reached from the `claims` links of the open negotiations Metric. `track` (required) is a group `key` from that Metric (a whole track or one step of a track); a key that is not a configured group is a 404 that never echoes it. "
                + "`serviceLine` is `all` (default), `air` or `ground`. `division` (optional) is a Reporting Division `key` from the divisions route; another Provider's key or an unknown key is a 400 that never echoes the value. "
                + "The list is the newest trip load only (`snapshotDate`), as of that load, with no month to choose. It lists each claim's reference (run number, else encounter id), date of service, payer and payer category, Reporting Division, track (the configured track name), step, last action date and balance due, "
                + "largest balance due first, then by claim reference. Payer and step text is cleaned and cut to 120 characters. `total` and `balanceDue` (positive balances only) cover every matching claim and equal the group's row in the Metric for the same filters. "
                + "`page` starts at 1 and `pageSize` is at most 100. More than 10,000 matching claims returns 422. Claim data is PHI: it needs the claims permission and the read is audited. Returns 404 when the Provider is not one the caller may read in full.")
            .Produces<NegotiationClaimsResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet($"/{AttentionCatalog.OpenNegotiations}/export", Export)
            .WithName("ExportOpenNegotiationClaims")
            .WithSummary("Download the claims in one negotiation group as CSV")
            .WithDescription(
                "The same claims, in the same order, as the open negotiations list route, as a CSV file with every cell quoted and spreadsheet formulas neutralized. "
                + "The file name is built from the check and the date only. Claim data is PHI: it needs the claims permission and the download is audited. "
                + "More than 10,000 matching claims returns 422.")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    public static async Task<IResult> Claims(
        [AsParameters] NegotiationClaimsRequest request, ClaimsPrincipal user, ProviderAccess access, [AsParameters] NegotiationClaimsServices services, CancellationToken cancellationToken)
    {
        if (await access.ResolveAsync(user, request.ProviderId, cancellationToken) is not { } id)
        {
            return Results.NotFound();
        }

        int size = request.PageSize ?? ClaimAttentionEndpoints.DefaultPageSize;
        int number = request.Page ?? 1;
        if (size is < 1 or > ClaimAttentionEndpoints.MaxPageSize || number is < 1 or > ClaimAttentionEndpoints.MaxPage)
        {
            return MetricEndpointSupport.Invalid("page", $"pageSize must be 1 to {ClaimAttentionEndpoints.MaxPageSize} and page 1 to {ClaimAttentionEndpoints.MaxPage}.");
        }

        (NegotiationClaimsFilter? filter, IResult? invalid) = await ValidateAsync(id, new NegotiationQuery(request.Track, request.ServiceLine, request.Division), access, services.Options.Value, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        if (ClaimAttentionEndpoints.PortalUserId(user) is not { } portalUserId)
        {
            return Results.NotFound();
        }

        NegotiationClaims result;
        try
        {
            result = await services.Claims.GetClaimsAsync(id, filter!, new AttentionPage(number, size), cancellationToken);
        }
        catch (WarehouseResultTooLargeException)
        {
            return TooMany();
        }

        NegotiationClaimResponse[] rows = [.. result.Claims.Select(c => ToResponse(c, filter!.Group.Track))];
        await AuditAsync(services.Audit, id, portalUserId, new AuditRead(AuditActions.ClaimsList, AttentionCatalog.OpenNegotiations, default, rows.Length, filter!.Group.Key), result, cancellationToken);
        string? through = await access.DataThroughAsync(id, IOpenNegotiationsMetric.Definition.Key, filter.ServiceLine, cancellationToken);
        NegotiationClaimsResponse response = new(
            request.ProviderId,
            AttentionCatalog.OpenNegotiations,
            new NegotiationTrackResponse(filter.Group.Key, filter.Group.Name),
            MetricEndpointSupport.ServiceLineName(filter.ServiceLine),
            FormatDate(result.SnapshotDate),
            through,
            result.Total,
            result.BalanceDue,
            number,
            size,
            rows);
        return Results.Ok(response with { Division = filter.Division?.Key, DivisionName = filter.Division?.Name });
    }

    public static async Task<IResult> Export(
        [AsParameters] NegotiationClaimsExportRequest request, ClaimsPrincipal user, ProviderAccess access, [AsParameters] NegotiationClaimsServices services, TimeProvider time, CancellationToken cancellationToken)
    {
        if (await access.ResolveAsync(user, request.ProviderId, cancellationToken) is not { } id)
        {
            return Results.NotFound();
        }

        (NegotiationClaimsFilter? filter, IResult? invalid) = await ValidateAsync(id, new NegotiationQuery(request.Track, request.ServiceLine, request.Division), access, services.Options.Value, cancellationToken);
        if (invalid is not null)
        {
            return invalid;
        }

        if (ClaimAttentionEndpoints.PortalUserId(user) is not { } portalUserId)
        {
            return Results.NotFound();
        }

        NegotiationClaims result;
        try
        {
            result = await services.Claims.GetClaimsAsync(id, filter!, null, cancellationToken);
        }
        catch (WarehouseResultTooLargeException)
        {
            return TooMany();
        }

        await AuditAsync(services.Audit, id, portalUserId, new AuditRead(AuditActions.ClaimsExport, AttentionCatalog.OpenNegotiations, default, result.Claims.Count, filter!.Group.Key), result, cancellationToken);

        string fileName = $"prism-needs-attention-open-negotiations-{time.GetUtcNow():yyyy-MM-dd}.csv";
        string track = filter.Group.Track;
        IReadOnlyList<NegotiationClaim> exported = result.Claims;
        return Results.Stream(
            async stream =>
            {
                var output = PipeWriter.Create(stream, new StreamPipeWriterOptions(leaveOpen: true));
                CsvWriter.Write(output, CsvHeader, exported.Select(c => CsvRow(c, track)));
                await output.CompleteAsync();
            },
            "text/csv; charset=utf-8",
            fileName);
    }

    private static readonly string[] CsvHeader =
    [
        "Claim", "Service date", "Payer", "Payer category", "Reporting division", "Track", "Step", "Last action date", "Balance due",
    ];

    private static async Task AuditAsync(IAuditLog audit, int providerId, long portalUserId, AuditRead read, NegotiationClaims result, CancellationToken cancellationToken)
    {
        if (result.SnapshotDate is { } load)
        {
            await audit.WriteAsync(providerId, portalUserId, read with { Period = new ApPeriod(load.Year, load.Month) }, cancellationToken);
        }
    }

    private static CsvCell[] CsvRow(NegotiationClaim c, string track) =>
    [
        c.ClaimRef,
        FormatDate(c.ServiceDate) ?? "",
        c.Payer,
        c.PayerCategory ?? "",
        c.ReportingDivision,
        track,
        c.Step,
        FormatDate(c.LastActionDate) ?? "",
        CsvCell.Number(c.BalanceDue),
    ];

    private static string? FormatDate(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static NegotiationClaimResponse ToResponse(NegotiationClaim c, string track) => new(
        c.EncounterId.ToString(CultureInfo.InvariantCulture),
        c.ClaimRef,
        FormatDate(c.ServiceDate),
        c.Payer,
        c.PayerCategory,
        c.ReportingDivision,
        track,
        c.Step,
        FormatDate(c.LastActionDate),
        c.BalanceDue);

    private static IResult TooMany() =>
        Results.Problem(
            statusCode: StatusCodes.Status422UnprocessableEntity,
            title: "Too many claims",
            detail: "More than 10,000 claims match the filters given.");

    private static async Task<(NegotiationClaimsFilter? Filter, IResult? Invalid)> ValidateAsync(
        int providerId, NegotiationQuery query, ProviderAccess access, OpenNegotiationsOptions options, CancellationToken cancellationToken)
    {
        if (query.Track is not { Length: > 0 and <= OpenNegotiationsOptions.MaxKeyLength } key
            || options.Configured().FirstOrDefault(g => string.Equals(g.Key, key, StringComparison.Ordinal)) is not { } group)
        {
            return (null, Results.NotFound());
        }

        if (!MetricEndpointSupport.TryParseServiceLine(query.ServiceLine, out ServiceLineFilter serviceLine))
        {
            return (null, MetricEndpointSupport.Invalid("serviceLine", "serviceLine must be all, air or ground."));
        }

        DivisionSelection selection = await access.ResolveDivisionAsync(providerId, query.Division, cancellationToken);
        if (selection.Error is { } error)
        {
            return (null, MetricEndpointSupport.Invalid("division", error));
        }

        return (new NegotiationClaimsFilter(group, serviceLine, selection.Division), null);
    }

    private readonly record struct NegotiationQuery(string? Track, string? ServiceLine, string? Division);
}

internal sealed record NegotiationClaimsRequest(string ProviderId, string? Track, string? ServiceLine, string? Division, int? Page, int? PageSize);

internal sealed record NegotiationClaimsExportRequest(string ProviderId, string? Track, string? ServiceLine, string? Division);

internal readonly record struct NegotiationClaimsServices(IOpenNegotiationClaims Claims, IAuditLog Audit, IOptions<OpenNegotiationsOptions> Options);

public sealed record NegotiationClaimsResponse(
    string ProviderId,
    string Check,
    NegotiationTrackResponse Track,
    string ServiceLine,
    string? SnapshotDate,
    string? DataThrough,
    int Total,
    decimal BalanceDue,
    int Page,
    int PageSize,
    IReadOnlyList<NegotiationClaimResponse> Claims)
{
    public string? Division { get; init; }

    public string? DivisionName { get; init; }
}

public sealed record NegotiationClaimResponse(
    [property: Phi] string Id,
    [property: Phi] string ClaimRef,
    [property: Phi] string? ServiceDate,
    [property: Phi] string Payer,
    [property: Phi] string? PayerCategory,
    [property: Phi] string ReportingDivision,
    [property: Phi] string Track,
    [property: Phi] string Step,
    [property: Phi] string? LastActionDate,
    [property: Phi] decimal BalanceDue);
