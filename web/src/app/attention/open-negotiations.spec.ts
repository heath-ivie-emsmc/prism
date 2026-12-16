import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { of } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { axeViolations } from '../axe';
import { DashboardFilterContext } from '../dashboard/dashboard-filter-context';
import { BASE, PROVIDER, bootstrap, settle } from '../saved-views/saved-views.testing';
import { CLAIMS_PERMISSION } from './attention.service';
import { NeedsAttentionComponent } from './needs-attention.component';
import {
  NegotiationClaimDto, NegotiationClaimsDto, isTooManyClaims, negotiationsCount, negotiationsDownloadFailureMessage, negotiationsHeading, negotiationsScopeNote, negotiationsTooManyMessage,
  negotiationsUnavailable, toNegotiationRow,
} from './open-negotiations';

const HOSTILE = '<img src=x onerror=alert(1)>';
const claim = (id: string, over: Partial<NegotiationClaimDto> = {}): NegotiationClaimDto => ({
  id, claimRef: `RW-${id}`, serviceDate: '2026-10-02', payer: 'BLUE CROSS', payerCategory: 'Insurance', reportingDivision: 'North', track: 'Commercial Ins Review/Appeal',
  step: 'Sent Appeal Letter', lastActionDate: '2026-12-01', balanceDue: 500, ...over,
});
const DTO: NegotiationClaimsDto = {
  providerId: '526', check: 'open_negotiations', track: { key: 'commercial-ins-review-appeal', name: 'Commercial Ins Review/Appeal' }, serviceLine: 'all',
  snapshotDate: '2026-12-14', dataThrough: '2026-12-14', total: 2, balanceDue: 750, page: 1, pageSize: 25,
  claims: [claim('1001'), claim('1005', { balanceDue: 250, payer: HOSTILE, serviceDate: null, lastActionDate: null, step: '' })],
};
const LIST = `${BASE}/claims/attention/open_negotiations`;
const ALLOWED = ['prism.app', 'prism.dashboard.view', CLAIMS_PERMISSION];

describe('open negotiations helpers', () => {
  it('writes each row as words and names a missing date or step', () => {
    expect(toNegotiationRow(DTO.claims[0]!)).toEqual({
      id: '1001', claimRef: 'RW-1001', serviceDate: '10/02/2026', payer: 'BLUE CROSS', payerCategory: 'Insurance', division: 'North', track: 'Commercial Ins Review/Appeal',
      step: 'Sent Appeal Letter', lastAction: '12/01/2026', balance: '$500.00',
    });
    const bare = toNegotiationRow(DTO.claims[1]!);
    expect([bare.serviceDate, bare.lastAction, bare.step]).toEqual(['Not recorded', 'Not recorded', 'Not recorded']);
  });

  it('names the track from the response and counts every match', () => {
    expect(negotiationsHeading(DTO)).toBe('IDR and open negotiations: Commercial Ins Review/Appeal');
    expect(negotiationsHeading(null)).toBe('IDR and open negotiations');
    expect(negotiationsCount(DTO)).toBe('2 claims, $750.00 balance due');
  });

  it('says the list is what is open now and the period does not apply', () => {
    expect(negotiationsScopeNote(DTO)).toContain('as of the load of');
    expect(negotiationsScopeNote(DTO)).toContain('The period does not apply');
    expect(negotiationsScopeNote(null)).toContain('as of the newest load');
  });

  it('explains each empty state', () => {
    expect(negotiationsUnavailable(DTO, false)).toContain('Choose a group');
    expect(negotiationsUnavailable(DTO, true)).toBe('');
    expect(negotiationsUnavailable({ ...DTO, claims: [], total: 0 }, true)).toContain('No claims are open in this group');
    expect(negotiationsUnavailable({ ...DTO, claims: [] }, true)).toContain('no claims on this page');
  });

  it('offers only the narrowing not already applied, by the Provider Label', () => {
    expect(isTooManyClaims(new HttpErrorResponse({ status: 422 }))).toBe(true);
    expect(isTooManyClaims(new HttpErrorResponse({ status: 503 }))).toBe(false);
    expect(negotiationsTooManyMessage(false, 'Base location')).toContain('Choose a base location');
    expect(negotiationsTooManyMessage(true, 'Base location')).toContain('single Service Line');
    expect(negotiationsDownloadFailureMessage(new HttpErrorResponse({ status: 422 }), false, 'Base location')).toContain('cannot be downloaded');
    expect(negotiationsDownloadFailureMessage(new HttpErrorResponse({ status: 500 }), false, 'Base location')).toContain("couldn't be downloaded");
  });
});

describe('NeedsAttentionComponent with the open negotiations check', () => {
  function start(query: string, permissions: string[]) {
    const route = { provide: ActivatedRoute, useValue: { paramMap: of(convertToParamMap({})), queryParamMap: of(convertToParamMap(Object.fromEntries(new URLSearchParams(query)))) } };
    const http = bootstrap({ me: { providers: [{ ...PROVIDER, permissions }] }, providers: [route] });
    const fixture: ComponentFixture<NeedsAttentionComponent> = TestBed.createComponent(NeedsAttentionComponent);
    return { http, fixture };
  }

  async function open(query: string, permissions = ALLOWED, dto: object = DTO) {
    const { http, fixture } = start(query, permissions);
    await settle(fixture, http, { [LIST]: dto });
    return { fixture, http, root: fixture.nativeElement as HTMLElement };
  }

  const crumbsOf = (root: HTMLElement) =>
    [...root.querySelectorAll('ems-breadcrumbs a, ems-breadcrumbs [aria-current]')].map((e) => [e.textContent!.trim().replace(/^home\s*/, ''), e.getAttribute('href')]);

  it('lists the claims with every column, the stamp and the open-now note, with no period, tabs or summary', async () => {
    const { root, http } = await open('check=open_negotiations&track=commercial-ins-review-appeal');

    expect(root.querySelector('h2')!.textContent).toContain('IDR and open negotiations: Commercial Ins Review/Appeal');
    expect(root.textContent).toContain('2 claims, $750.00 balance due');
    expect(root.querySelector('app-freshness-stamp')!.textContent).toContain('Data through');
    expect(root.textContent).toContain('The period does not apply');
    expect(root.querySelector('ems-select')).toBeNull();
    expect(root.querySelector('app-segmented-control')).toBeNull();
    expect(root.querySelector('app-attention-summary')).toBeNull();
    expect([...root.querySelectorAll('thead th')].map((th) => th.textContent!.trim())).toEqual(['Claim', 'Payer', 'Track', 'Step', 'Last action date', 'Base location', 'Balance due']);
    expect([...root.querySelectorAll('tbody tr:first-child td')].slice(1, 5).map((td) => td.textContent!.trim())).toEqual(['Commercial Ins Review/Appeal', 'Sent Appeal Letter', '12/01/2026', 'North']);
    const first = root.querySelector('tbody tr')!.textContent!.replace(/\s+/g, ' ');
    for (const text of ['RW-1001', 'Service date 10/02/2026', 'BLUE CROSS', 'Insurance', 'North', 'Commercial Ins Review/Appeal', 'Sent Appeal Letter', '12/01/2026', '$500.00']) {
      expect(first).toContain(text);
    }
    expect(root.querySelector('tbody img')).toBeNull();
    expect(root.textContent).toContain(HOSTILE);
    expect(root.querySelector('ems-pagination')).not.toBeNull();
    expect(root.querySelector('button[aria-label^="Download CSV for IDR and open negotiations"]')).not.toBeNull();
    expect(http.match((r) => r.url.endsWith('/claims/attention/counts'))).toHaveLength(0);
    expect(await axeViolations(root)).toEqual([]);
  });

  it('shows one Data Through, the load date of the list, and no month-end stamp in the subtitle', async () => {
    const { root } = await open('check=open_negotiations&track=commercial-ins-review-appeal&line=air');

    expect(root.textContent!.match(/Data through/g)).toHaveLength(1);
    expect(root.querySelector('.page__subtitle')!.textContent).not.toContain('Data through');
  });

  it('shows the trail Dashboard, IDR and open negotiations, then the track named by the response', async () => {
    const { root } = await open('check=open_negotiations&track=commercial-ins-review-appeal&line=air');

    expect(crumbsOf(root)).toEqual([
      ['Dashboard', '/dashboard'],
      ['IDR and open negotiations', '/dashboard/metrics/open_negotiations?line=air'],
      ['Commercial Ins Review/Appeal', null],
    ]);
  });

  for (const [line, address, badge] of [
    ['air', '&line=air', 'Air · '],
    ['ground', '&line=ground', 'Ground · '],
    ['all', '', 'All service lines · '],
  ] as const) {
    it(`states the Service Line the API applied in the Context Badge: ${line}`, async () => {
      const { root } = await open(`check=open_negotiations&track=commercial-ins-review-appeal${address}`, ALLOWED, { ...DTO, serviceLine: line });

      expect(root.querySelector('app-open-negotiation-claims app-context-badge')!.textContent!.trim()).toMatch(new RegExp(`^${badge}`));
    });
  }

  it('names the division the API applied in the Context Badge, as text', async () => {
    const { root } = await open('check=open_negotiations&track=commercial-ins-review-appeal&line=ground&division=north', ALLOWED, { ...DTO, serviceLine: 'ground', division: 'north', divisionName: 'North <b>base</b>' });

    expect(root.querySelector('app-open-negotiation-claims app-context-badge')!.textContent!.trim()).toBe('Ground · North <b>base</b>');
  });

  it('sends the track, Service Line and division from the address and names the division the API applied, as text', async () => {
    const { http, fixture } = start('check=open_negotiations&track=commercial-ins-review-appeal&line=ground&division=north', ALLOWED);
    await settle(fixture, http, {}, false);
    const request = http.match((r) => r.url === LIST)[0]!;
    expect([request.request.params.get('track'), request.request.params.get('serviceLine'), request.request.params.get('division')]).toEqual(['commercial-ins-review-appeal', 'ground', 'north']);
    request.flush({ ...DTO, division: 'north', divisionName: 'North <b>base</b>' });
    await settle(fixture, http, {});
    const root = fixture.nativeElement as HTMLElement;

    expect(root.textContent).toContain('North <b>base</b>');
    expect(root.querySelector('app-open-negotiation-claims b')).toBeNull();
    expect(crumbsOf(root)[1]).toEqual(['IDR and open negotiations', '/dashboard/metrics/open_negotiations?line=ground']);
  });

  it('asks for every Service Line when the link named none, and crumbs back to all lines', async () => {
    const { http, fixture } = start('check=open_negotiations&track=commercial-ins-review-appeal', ALLOWED);
    await settle(fixture, http, {}, false);
    const request = http.match((r) => r.url === LIST)[0]!;

    expect(request.request.params.has('serviceLine')).toBe(false);
    expect(request.request.params.has('division')).toBe(false);
    request.flush(DTO);
    await settle(fixture, http, {});
    expect(crumbsOf(fixture.nativeElement as HTMLElement)[1]).toEqual(['IDR and open negotiations', '/dashboard/metrics/open_negotiations?line=all']);
  });

  it('drops a malformed track or division from the address: nothing is asked without a track, and a bad division is never sent', async () => {
    const bad = await open('check=open_negotiations&track=Commercial%20Ins');
    expect(bad.root.textContent).toContain('Choose a group');
    expect(bad.http.match((r) => r.url === LIST)).toHaveLength(0);
    expect(crumbsOf(bad.root)[2]).toEqual(['Group', null]);
    TestBed.resetTestingModule();

    const { http, fixture } = start('check=open_negotiations&track=a&division=north%20base&line=both', ALLOWED);
    await settle(fixture, http, {}, false);
    const request = http.match((r) => r.url === LIST)[0]!;
    expect(request.request.params.has('division')).toBe(false);
    expect(request.request.params.has('serviceLine')).toBe(false);
  });

  it('pages through the claims', async () => {
    const { http, fixture } = start('check=open_negotiations&track=a', ALLOWED);
    await settle(fixture, http, {}, false);
    const request = http.match((r) => r.url === LIST)[0]!;
    expect([request.request.params.get('page'), request.request.params.get('pageSize')]).toEqual(['1', '25']);
    request.flush({ ...DTO, total: 60 });
    await settle(fixture, http, {});

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Showing 2 of 60 claims');
  });

  it('shows the no-access note and reads nothing without the claims permission', async () => {
    const { root, http } = await open('check=open_negotiations&track=a', ['prism.app', 'prism.dashboard.view']);

    expect(root.textContent).toContain("You don't have access to claim details.");
    expect(http.match((r) => r.url === LIST)).toHaveLength(0);
  });

  it('on more than 10,000 matches says how to narrow the list, with no retry and no server text', async () => {
    const { http, fixture } = start('check=open_negotiations&track=a', ALLOWED);
    TestBed.inject(DashboardFilterContext).serviceLine.set('ground');
    await settle(fixture, http, {}, false);
    http.match((r) => r.url === LIST)[0]!.flush({ title: 'Host=secret.internal' }, { status: 422, statusText: 'Unprocessable' });
    await settle(fixture, http, {});
    const root = fixture.nativeElement as HTMLElement;

    expect(root.querySelector('app-open-negotiation-claims ems-message')!.textContent).toContain('too many to list');
    expect(root.textContent).toContain('Choose a reporting division');
    expect(root.querySelector('app-load-problem')).toBeNull();
    expect(root.textContent).not.toContain('secret.internal');
    expect(await axeViolations(root)).toEqual([]);
  });

  it('says there are no claims in the track when the list is empty', async () => {
    const { root } = await open('check=open_negotiations&track=a', ALLOWED, { ...DTO, claims: [], total: 0, balanceDue: 0 });

    expect(root.textContent).toContain('No claims are open in this group');
    expect(root.querySelector('table')).toBeNull();
  });
});
