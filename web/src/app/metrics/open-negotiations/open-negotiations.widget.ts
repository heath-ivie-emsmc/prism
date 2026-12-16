import { WidgetData, limit, money, moneyExact, whole } from '../../saved-views/widget-data';
import { negotiationsLinkName, negotiationsRoute } from '../drill-link';
import { NO_OPEN_NEGOTIATIONS, OPEN_NOW_NOTE, byCount, byTrackName } from './open-negotiations';
import { OpenNegotiationsDto } from './open-negotiations.dto';

/**
 * Open negotiations for a Saved View widget. The column is ordered by claims, highest first; the table is A to Z by group (a configured track or step) with the total
 * last, and each group links to its claims only through the server-issued `claims` link. The figures are what is open now, so the period does not apply.
 */
export function fromOpenNegotiations(dto: OpenNegotiationsDto): WidgetData {
  const caption = 'IDR and open negotiations by group';
  const rows = dto.rows ?? [];
  if (rows.length === 0) {
    return {
      summary: `${NO_OPEN_NEGOTIATIONS}.`,
      table: { caption, columns: [], rows: [] },
      categories: [],
      series: [],
      headline: null,
      dataThrough: dto.dataThrough ?? null,
      caveat: OPEN_NOW_NOTE,
      empty: true,
      unit: 'count',
    };
  }
  const claims = rows.reduce((sum, r) => sum + r.claims, 0);
  const balance = rows.reduce((sum, r) => sum + r.balanceDue, 0);
  const ranked = byCount(rows);
  const named = byTrackName(rows);
  const top = ranked[0]!;
  return {
    summary: limit(
      `IDR and open negotiations: ${whole(claims)} ${claims === 1 ? 'claim' : 'claims'} in ${rows.length === 1 ? '1 group' : `${rows.length} groups`}, ${money(balance)} balance due. Most are in ${top.track.name}, with ${whole(top.claims)}.`,
    ),
    table: {
      caption,
      columns: ['Group', 'Claims', 'Balance due'],
      rows: [...named.map((r) => [r.track.name, whole(r.claims), moneyExact(r.balanceDue)]), ['All groups', whole(claims), moneyExact(balance)]],
    },
    rowLinks: [
      ...named.map((r) => {
        const route = negotiationsRoute(r.links);
        return route ? { ...route, name: negotiationsLinkName(r.track.name) } : null;
      }),
      null,
    ],
    categories: ranked.map((r) => r.track.name),
    series: [{ name: 'Claims', values: ranked.map((r) => r.claims) }],
    headline: { value: whole(claims), note: `${moneyExact(balance)} balance due` },
    dataThrough: dto.dataThrough ?? null,
    caveat: OPEN_NOW_NOTE,
    empty: false,
    unit: 'count',
  };
}
