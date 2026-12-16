import { HttpErrorResponse } from '@angular/common/http';
import { formatDate } from '../dashboard/dashboard-format';
import { shortDate } from '../shared/data-through';
import { downloadFailureMessage, formatMoney } from './attention';

/** One claim in a negotiation group. Every field is PHI: it is shown, never logged or stored by the browser. */
export interface NegotiationClaimDto {
  readonly id: string;
  readonly claimRef: string;
  /** yyyy-MM-dd, or null when the transport has none. */
  readonly serviceDate: string | null;
  readonly payer: string;
  readonly payerCategory: string | null;
  readonly reportingDivision: string;
  /** The configured name of the claim's track. */
  readonly track: string;
  readonly step: string;
  /** yyyy-MM-dd, or null when none is recorded. */
  readonly lastActionDate: string | null;
  /** What is still owed. */
  readonly balanceDue: number;
}

/** Response of GET .../claims/attention/open_negotiations: one group's claims on the newest trip load, with no month to choose. */
export interface NegotiationClaimsDto {
  readonly providerId: string;
  readonly check: 'open_negotiations';
  readonly track: { readonly key: string; readonly name: string };
  readonly serviceLine: string;
  readonly snapshotDate: string | null;
  readonly dataThrough: string | null;
  /** Every matching claim, more than `claims` when paged. */
  readonly total: number;
  /** Positive balances only, across every matching claim. */
  readonly balanceDue: number;
  readonly page: number;
  readonly pageSize: number;
  readonly claims: readonly NegotiationClaimDto[];
  /** The Reporting Division the claims are limited to, by key, and its warehouse name (text only); null for every division. */
  readonly division?: string | null;
  readonly divisionName?: string | null;
}

/** What the open negotiations check is asked about: one group (by its key, carried in `track`) and, optionally, the Service Line and the Reporting Division, as the server-built link gave them. */
export interface NegotiationsQuery {
  readonly providerId: string;
  readonly track: string;
  /** Air or ground, or null for every Service Line. */
  readonly line: 'air' | 'ground' | null;
  readonly division: string | null;
}

/** One claim row, precomputed for the template. Every value is PHI or warehouse text, bound as text only. */
export interface NegotiationRowView {
  readonly id: string;
  readonly claimRef: string;
  readonly serviceDate: string;
  readonly payer: string;
  readonly payerCategory: string;
  readonly division: string;
  readonly track: string;
  readonly step: string;
  readonly lastAction: string;
  readonly balance: string;
}

export function toNegotiationRow(claim: NegotiationClaimDto): NegotiationRowView {
  return {
    id: claim.id,
    claimRef: claim.claimRef,
    serviceDate: claim.serviceDate ? formatDate(claim.serviceDate) : 'Not recorded',
    payer: claim.payer,
    payerCategory: claim.payerCategory ?? '',
    division: claim.reportingDivision,
    track: claim.track || 'Not recorded',
    step: claim.step || 'Not recorded',
    lastAction: claim.lastActionDate ? formatDate(claim.lastActionDate) : 'Not recorded',
    balance: formatMoney(claim.balanceDue),
  };
}

/** "IDR and open negotiations: Open Negotiation Submitted". The group name comes from the response, never from the address. */
export function negotiationsHeading(dto: NegotiationClaimsDto | null): string {
  return dto?.track?.name ? `IDR and open negotiations: ${dto.track.name}` : 'IDR and open negotiations';
}

/** "5 claims, $990.00 balance due". */
export function negotiationsCount(dto: NegotiationClaimsDto | null): string {
  if (!dto) return '';
  return `${dto.total} ${dto.total === 1 ? 'claim' : 'claims'}, ${formatMoney(dto.balanceDue)} balance due`;
}

/** The sentence under the heading: the list is the newest trip load, as of its date, and the period does not apply. */
export function negotiationsScopeNote(dto: NegotiationClaimsDto | null): string {
  const load = shortDate(dto?.snapshotDate);
  const asOf = load ? `as of the load of ${load}` : 'as of the newest load';
  return `What is open now: the claims in this group ${asOf}. The period does not apply.`;
}

/** The sentence shown instead of the list: no group in the address, or no claims. Empty when there are rows. */
export function negotiationsUnavailable(dto: NegotiationClaimsDto | null, hasTrack: boolean): string {
  if (!hasTrack) return 'Choose a group on the IDR and open negotiations card to see its claims.';
  if (!dto || dto.claims.length > 0) return '';
  return dto.total > 0 ? 'There are no claims on this page.' : 'No claims are open in this group on the newest load.';
}

/** True for the API's refusal to list more than 10,000 matching claims. */
export function isTooManyClaims(error: unknown): boolean {
  return error instanceof HttpErrorResponse && error.status === 422;
}

/** How to narrow a list of more than 10,000 claims, naming the Reporting Division by the Provider's Label only when it is not already applied. */
function negotiationsNarrowing(hasDivision: boolean, divisionTerm: string): string {
  return hasDivision ? 'Choose a single Service Line on the dashboard, then open the group again.' : `Choose a ${divisionTerm.toLowerCase()} on the dashboard, then open the group again.`;
}

export function negotiationsTooManyMessage(hasDivision: boolean, divisionTerm: string): string {
  return `More than 10,000 claims match, too many to list. ${negotiationsNarrowing(hasDivision, divisionTerm)}`;
}

/** What to announce when the CSV could not be downloaded. Plain words by status; nothing from the server body is shown. */
export function negotiationsDownloadFailureMessage(error: unknown, hasDivision: boolean, divisionTerm: string): string {
  if (isTooManyClaims(error)) return `More than 10,000 claims match, so they cannot be downloaded. ${negotiationsNarrowing(hasDivision, divisionTerm)}`;
  return downloadFailureMessage(error);
}
