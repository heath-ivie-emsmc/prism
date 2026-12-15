using Prism.Application.Metrics;
using Prism.Application.Warehouse;

namespace Prism.Application.Attention;

public sealed record NegotiationClaimsFilter(NegotiationGroup Group, ServiceLineFilter ServiceLine, ReportingDivision? Division = null);

public sealed record NegotiationClaim(
    long EncounterId,
    string ClaimRef,
    DateOnly? ServiceDate,
    string Payer,
    string? PayerCategory,
    string ReportingDivision,
    string Step,
    DateOnly? LastActionDate,
    decimal BalanceDue);

public sealed record NegotiationClaims(DateOnly? SnapshotDate, IReadOnlyList<NegotiationClaim> Claims, int Total, decimal BalanceDue);

public interface IOpenNegotiationClaims
{
    Task<NegotiationClaims> GetClaimsAsync(int providerId, NegotiationClaimsFilter filter, AttentionPage? page, CancellationToken cancellationToken);
}
