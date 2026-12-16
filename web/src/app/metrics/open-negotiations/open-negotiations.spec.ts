import { describe, expect, it } from 'vitest';
import { negotiationsRoute } from '../drill-link';
import { defaultLabels } from '../../dashboard/service-line';
import { NO_OPEN_NEGOTIATIONS, noNegotiationsText, toNegotiationsCard } from './open-negotiations';
import { OpenNegotiationsDto, OpenNegotiationsRowDto } from './open-negotiations.dto';
import { fromOpenNegotiations } from './open-negotiations.widget';

const HOSTILE = '<img src=x onerror=alert(1)>';
const link = (href: string) => [{ rel: 'claims', href, title: 'IDR and open negotiations' }];
const claimsLink = (track: string, extra = '') => link(`/api/v1/providers/526/claims/attention/open_negotiations?track=${track}${extra}`);
const row = (key: string, name: string, claims: number, balanceDue: number, withLink = true): OpenNegotiationsRowDto => ({
  track: { key, name },
  claims,
  balanceDue,
  ...(withLink ? { links: claimsLink(key) } : { links: [] }),
});
const DTO: OpenNegotiationsDto = {
  metric: { key: 'open_negotiations', name: 'IDR and open negotiations', description: 'd', unit: 'claims' },
  providerId: '526',
  serviceLine: 'all',
  rows: [row('medicaid-review-appeal', 'Medicaid Review/Appeal', 12, 18_400.5), row('air-ins-review-appeal', 'Air Ins Review/Appeal', 7, 96_000), row('commercial-ins-review-appeal', 'Commercial Ins Review/Appeal', 7, 41_250)],
  total: { claims: 26, balanceDue: 155_650.5 },
  dataThrough: '2026-12-14',
};

describe('negotiationsRoute', () => {
  it('maps a claims link to the review page with only the validated track, Service Line and division', () => {
    expect(negotiationsRoute(claimsLink('commercial-ins-review-appeal'))).toEqual({
      commands: ['/dashboard/needs-attention'],
      queryParams: { check: 'open_negotiations', track: 'commercial-ins-review-appeal' },
    });
    expect(negotiationsRoute(claimsLink('second-level-appeal', '&serviceLine=air&division=north-base'))!.queryParams).toEqual({
      check: 'open_negotiations', track: 'second-level-appeal', line: 'air', division: 'north-base',
    });
  });

  it('accepts a step group key up to the longest key the API issues', () => {
    const key = `${'a'.repeat(32)}--${'b'.repeat(32)}`;

    expect(negotiationsRoute(claimsLink(key))!.queryParams['track']).toBe(key);
  });

  it('ignores a link that is not an open negotiations link the API issues', () => {
    for (const href of [
      'https://evil.example/api/v1/providers/526/claims/attention/open_negotiations?track=a',
      '/api/v1/providers/526/claims/attention/open_ar?track=a',
      '/api/v1/providers/526/claims/attention/open_negotiations',
      '/api/v1/providers/526/claims/attention/open_negotiations?track=Commercial',
      '/api/v1/providers/526/claims/attention/open_negotiations?track=a%20b',
      '/api/v1/providers/526/claims/attention/open_negotiations?track=' + 'a'.repeat(67),
      '/api/v1/providers/526/claims/attention/open_negotiations?track=a&serviceLine=both',
      '/api/v1/providers/526/claims/attention/open_negotiations?track=a&division=north%20base',
      '/api/v1/providers/526/claims/attention/open_negotiations?track=a#x',
      '/api/v1/providers/526/claims/attention/open_negotiations?track=a&x=' + 'y'.repeat(400),
    ]) {
      expect(negotiationsRoute(link(href)), href).toBeNull();
    }
    expect(negotiationsRoute([{ rel: 'drill', href: '/api/v1/providers/526/claims/attention/open_negotiations?track=a', title: 'x' }])).toBeNull();
    expect(negotiationsRoute(undefined)).toBeNull();
  });
});

describe('noNegotiationsText', () => {
  it('is the plain sentence, with a full stop, when no filter narrowed the answer', () => {
    expect(noNegotiationsText({ line: null, divisionApplied: false, labels: defaultLabels('air') })).toBe('No open negotiations or IDR claims.');
  });

  it('names the Service Line and division that narrowed it, with no period', () => {
    expect(noNegotiationsText({ line: 'ground', divisionApplied: true, divisionName: 'North', labels: defaultLabels('both') })).toBe(
      'No open negotiations or IDR claims for North under Ground only. Try All reporting divisions or Air + ground.',
    );
  });
});

describe('toNegotiationsCard', () => {
  it('shows the total, the balance due and each track, highest count first and A to Z on a tie', () => {
    const card = toNegotiationsCard(DTO);

    expect(card.value).toBe('26');
    expect(card.footnote).toBe('$155,650.50 balance due');
    expect(card.tracks.map((t) => [t.name, t.claims, t.balance])).toEqual([
      ['Medicaid Review/Appeal', '12 claims', '$18,400.50'],
      ['Air Ins Review/Appeal', '7 claims', '$96,000.00'],
      ['Commercial Ins Review/Appeal', '7 claims', '$41,250.00'],
    ]);
    expect(card.tracks[0]!.route!.queryParams['track']).toBe('medicaid-review-appeal');
    expect(card.tracks[0]!.linkName).toBe('View the claims in Medicaid Review/Appeal');
  });

  it('gives a row no link when the API issued none, as for a user without the claims permission', () => {
    const card = toNegotiationsCard({ ...DTO, rows: [row('a', 'A track', 1, 10, false)], total: { claims: 1, balanceDue: 10 } });

    expect(card.tracks[0]!.route).toBeNull();
    expect(card.tracks[0]!.claims).toBe('1 claim');
  });

  it('says there are none, with a zero rather than a blank, when no track has claims', () => {
    expect(toNegotiationsCard({ ...DTO, rows: [], total: { claims: 0, balanceDue: 0 } })).toEqual({ value: '0', footnote: '', tracks: [], empty: true });
    expect(toNegotiationsCard(null).value).toBe('—');
  });
});

describe('fromOpenNegotiations', () => {
  it('orders the column by claims, highest first, and the table A to Z with the total last', () => {
    const data = fromOpenNegotiations(DTO);

    expect(data.categories).toEqual(['Medicaid Review/Appeal', 'Air Ins Review/Appeal', 'Commercial Ins Review/Appeal']);
    expect(data.series).toEqual([{ name: 'Claims', values: [12, 7, 7] }]);
    expect(data.table.columns).toEqual(['Group', 'Claims', 'Balance due']);
    expect(data.table.rows).toEqual([
      ['Air Ins Review/Appeal', '7', '$96,000.00'],
      ['Commercial Ins Review/Appeal', '7', '$41,250.00'],
      ['Medicaid Review/Appeal', '12', '$18,400.50'],
      ['All groups', '26', '$155,650.50'],
    ]);
    expect(data.headline).toEqual({ value: '26', note: '$155,650.50 balance due' });
    expect(data.caveat).toContain('The period does not apply');
    expect(data.dataThrough).toBe('2026-12-14');
  });

  it('links each table row to its own track from the server link, the total row to nothing, and draws no chart drill', () => {
    const data = fromOpenNegotiations({ ...DTO, rows: [...DTO.rows.slice(0, 2), row('commercial-ins-review-appeal', 'Commercial Ins Review/Appeal', 7, 41_250, false)] });

    expect(data.rowLinks!.map((l) => l?.queryParams['track'] ?? null)).toEqual(['air-ins-review-appeal', null, 'medicaid-review-appeal', null]);
    expect(data.rowLinks![0]!.name).toBe('View the claims in Air Ins Review/Appeal');
    expect(data.drills).toBeUndefined();
  });

  it('keeps a hostile track name as text and the summary under the limit', () => {
    const data = fromOpenNegotiations({ ...DTO, rows: [row('x', HOSTILE, 3, 1)], total: { claims: 3, balanceDue: 1 } });

    expect(data.table.rows[0]![0]).toBe(HOSTILE);
    expect(data.summary.length).toBeLessThanOrEqual(250);
  });

  it('says there are no open negotiations, not that the period has no data', () => {
    const data = fromOpenNegotiations({ ...DTO, rows: [], total: { claims: 0, balanceDue: 0 } });

    expect(data.empty).toBe(true);
    expect(data.summary).toBe(`${NO_OPEN_NEGOTIATIONS}.`);
  });
});
