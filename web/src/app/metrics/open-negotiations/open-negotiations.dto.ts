import type { LinkDto } from '../payer-mix/payer-mix.dto';

/** A configured negotiation track: its stable key (used in links) and its display name. */
export interface NegotiationTrackDto {
  readonly key: string;
  readonly name: string;
}

/** One track with claims on the newest trip load. `links` holds a `claims` link only for a user with the claims permission. */
export interface OpenNegotiationsRowDto {
  readonly track: NegotiationTrackDto;
  readonly claims: number;
  /** USD, positive balances only. */
  readonly balanceDue: number;
  readonly links?: readonly LinkDto[];
}

/** Response of GET /api/v1/providers/{providerId}/metrics/net-collections/open-negotiations: what is open now, with no period. */
export interface OpenNegotiationsDto {
  readonly metric: { readonly key: string; readonly name: string; readonly description: string; readonly unit: string };
  readonly providerId: string;
  readonly serviceLine: string;
  /** Ordered by claims, highest first. Empty when no configured track has claims. */
  readonly rows: readonly OpenNegotiationsRowDto[];
  /** Computed by the API from the rows. */
  readonly total: { readonly claims: number; readonly balanceDue: number };
  readonly dataThrough?: string | null;
  readonly division?: string | null;
  readonly divisionName?: string | null;
}
