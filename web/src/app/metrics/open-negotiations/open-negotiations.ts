import type { DrillRoute } from '../drill-link';
import { negotiationsLinkName, negotiationsRoute } from '../drill-link';
import { EmptyScope, emptyMessage } from '../../shared/empty-scope';
import { OpenNegotiationsDto, OpenNegotiationsRowDto } from './open-negotiations.dto';

const count = new Intl.NumberFormat('en-US');
const usd = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' });

/** The sentence shown when no configured track has claims. Never a blank or a dash. */
export const NO_OPEN_NEGOTIATIONS = 'No open negotiations or IDR claims';

/** Why the period filter changes nothing here. */
export const OPEN_NOW_NOTE = 'What is open on the newest load. The period does not apply.';

/** The empty sentence, naming the Service Line and division that narrowed it: "No open negotiations or IDR claims for North under Ground only. Try ...". No period: it does not apply. */
export function noNegotiationsText(scope: EmptyScope): string {
  return emptyMessage('open negotiations or IDR claims', '', `${NO_OPEN_NEGOTIATIONS}.`, scope);
}

/** One track row, worked out for a template. The name is warehouse-configured text, bound as text only. */
export interface NegotiationTrackView {
  readonly key: string;
  readonly name: string;
  readonly claims: string;
  readonly balance: string;
  /** Where the row leads, from the server-issued `claims` link, or null when there is none (no claims permission). */
  readonly route: DrillRoute | null;
  readonly linkName: string;
}

export interface NegotiationsCard {
  readonly value: string;
  readonly footnote: string;
  readonly tracks: readonly NegotiationTrackView[];
  readonly empty: boolean;
}

const byName = (a: OpenNegotiationsRowDto, b: OpenNegotiationsRowDto): number => a.track.name.localeCompare(b.track.name, 'en', { sensitivity: 'base' }) || a.track.key.localeCompare(b.track.key);

/** Highest claim count first, then A to Z, so the order never depends on the database. */
export function byCount(rows: readonly OpenNegotiationsRowDto[]): OpenNegotiationsRowDto[] {
  return [...rows].sort((a, b) => b.claims - a.claims || byName(a, b));
}

/** A to Z by track name. */
export function byTrackName(rows: readonly OpenNegotiationsRowDto[]): OpenNegotiationsRowDto[] {
  return [...rows].sort(byName);
}

export function claimsText(claims: number): string {
  return `${count.format(claims)} ${claims === 1 ? 'claim' : 'claims'}`;
}

export function toTrackView(row: OpenNegotiationsRowDto): NegotiationTrackView {
  return {
    key: row.track.key,
    name: row.track.name,
    claims: claimsText(row.claims),
    balance: usd.format(row.balanceDue),
    route: negotiationsRoute(row.links),
    linkName: negotiationsLinkName(row.track.name),
  };
}

const NONE: NegotiationsCard = { value: '—', footnote: '', tracks: [], empty: false };

/** The dashboard card: the total claims, the balance due, and one row per track, highest count first. */
export function toNegotiationsCard(dto: OpenNegotiationsDto | null): NegotiationsCard {
  if (!dto) return NONE;
  if (dto.rows.length === 0) return { value: '0', footnote: '', tracks: [], empty: true };
  const ranked = byCount(dto.rows);
  return {
    value: count.format(dto.total.claims),
    footnote: `${usd.format(dto.total.balanceDue)} balance due`,
    tracks: ranked.map(toTrackView),
    empty: false,
  };
}
