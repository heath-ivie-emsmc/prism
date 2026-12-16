import { AuthService } from '../auth/auth.service';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { rxResource } from '@angular/core/rxjs-interop';
import { of } from 'rxjs';
import {
  EmsBreadcrumbsComponent,
  EmsButtonDirective,
  EmsBreadcrumb,
} from '@ems-management-consultants/ui';
import { ContextBadgeComponent } from '../shared/context-badge.component';
import { FreshnessStampComponent } from '../shared/freshness-stamp.component';
import { DataFreshnessService } from '../shared/data-freshness.service';
import { MetricCatalogService, namesIgnoringPeriod } from '../metrics/metric-catalog.service';
import { DashboardFilterContext } from './dashboard-filter-context';
import { NetCollectionsService } from '../metrics/net-collections.service';
import { CleanClaimRateDto } from '../metrics/clean-claim-rate/clean-claim-rate.dto';
import { TransportVolumeDto } from '../metrics/transport-volume/transport-volume.dto';
import { OpenNegotiationsDto } from '../metrics/open-negotiations/open-negotiations.dto';
import { fetchOpenNegotiations } from '../metrics/open-negotiations/open-negotiations.loader';
import { OPEN_NOW_NOTE, noNegotiationsText, toNegotiationsCard } from '../metrics/open-negotiations/open-negotiations';
import { FilterBarComponent } from './filter-bar.component';
import { frameContext } from '../shared/fullscreen';
import { KpiCardComponent } from './kpi-card.component';
import { NetCashPanelComponent } from './net-cash-panel.component';
import { ProjectionPanelComponent } from './projection-panel.component';
import { SegmentOption, SegmentedControlComponent } from './segmented-control.component';
import { SkeletonComponent } from '../shared/skeleton.component';
import { CLEAN_CLAIM_GOAL, toCleanClaimCard } from './clean-claims';
import { MileUnit, toMilesCard, toTransportsCard } from './transport-volume';

const CRUMBS: EmsBreadcrumb[] = [{ label: 'Dashboard' }];

/** The top of the dashboard: Provider, Data Through, and the filters. The metrics below it arrive with the first Metric Catalog slice. */
@Component({
  selector: 'app-dashboard',
  imports: [ContextBadgeComponent, FreshnessStampComponent, EmsBreadcrumbsComponent, EmsButtonDirective, FilterBarComponent, KpiCardComponent, NetCashPanelComponent, ProjectionPanelComponent, RouterLink, SegmentedControlComponent, SkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="dashboard">
      <ems-breadcrumbs class="dashboard__crumbs" [items]="crumbs" />

      <header class="dashboard__header">
        <div class="dashboard__title">
          <h1>{{ providerName() }}</h1>
          <p class="dashboard__subtitle">
            Revenue overview
          </p>
          <app-freshness-stamp [dataThrough]="dataThroughIso()" />
          <app-context-badge [serviceLine]="badgeLine()" [divisionApplied]="pageDivisionApplied()" [labels]="labels()" />
        </div>

        <app-filter-bar label="Dashboard filters" [divisionIgnoredBy]="divisionIgnoredBy()" [periodIgnoredBy]="periodIgnoredBy()" />
      </header>

      @if (noAccess()) {
        <p class="dashboard__no-access" role="status"><strong>You don't have access to the dashboard for this organization.</strong><br />Ask your administrator to give you a role.</p>
      }

      <section class="dashboard__overview" aria-label="Key metrics">
        <app-net-cash-panel class="dashboard__cash" [dataThrough]="dataThroughIso()" [division]="divisionKey() ?? null" [labels]="labels()" [periodsLoading]="periodsLoading()" [providerId]="providerId()" [endPeriod]="endPeriod()" [serviceLine]="serviceLine()" [periodsError]="periodsError()" (retryPeriods)="retryPeriods()" />

        <div class="dashboard__tiles">
        <app-kpi-card [dataThrough]="dataThroughIso()" [serviceLine]="badgeLine()" [labels]="labels()" [divisionApplied]="transportsDivisionApplied()" title="Transports" helpKey="transport_volume" [value]="transportsCard().value" [delta]="transportsCard().delta" [footnote]="transportsCard().footnote" [caveat]="volumeCaveat()" [loading]="volumeLoading()" [expandable]="!volumeLoading() && !volumeFailed() && transportsCard().bars.length > 0" [context]="tileContext()">
          @if (volumeLoading()) {
            <app-skeleton height="4.75rem" />
          } @else if (volumeFailed()) {
            <p class="card-problem" role="status">
              We can't load this right now.
              <button emsButton="flat" type="button" (click)="retryVolume()">Try again</button>
            </p>
          } @else if (transportsCard().bars.length) {
            <div class="bars" role="img" [attr.aria-label]="transportsCard().description">
              @for (height of transportsCard().bars; track $index) {
                <span class="bars__col" [title]="transportsCard().titles[$index]!">
                  <span class="chart-label" [class.chart-label--current]="$last">{{ transportsCard().labels[$index] }}</span>
                  <span class="bars__track"><span class="bars__bar" [class.bars__bar--current]="$last" [style.height.%]="height"></span></span>
                </span>
              }
            </div>
          }
          @if (transportsCard().split.length) {
            <div kpiExpanded class="split" role="region" tabindex="0" aria-label="Transports by aircraft type or level of service">
              <table>
                <caption>Transports by aircraft type or level of service, {{ transportsCard().splitLatestName }}, next to {{ transportsCard().splitPriorName }}</caption>
                <thead>
                  <tr>
                    <th scope="col">Aircraft type or level of service</th>
                    <th scope="col">{{ transportsCard().splitLatestName }}</th>
                    <th scope="col">{{ transportsCard().splitPriorName }}</th>
                    <th scope="col">Change</th>
                    <th scope="col">Change %</th>
                  </tr>
                </thead>
                <tbody>
                  @for (row of transportsCard().split; track row.key) {
                    <tr>
                      <th scope="row">{{ row.name }}</th>
                      <td>{{ row.latest }}</td>
                      <td>{{ row.prior }}</td>
                      <td>{{ row.change }}</td>
                      <td>{{ row.changePercent }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          }
        </app-kpi-card>

        <app-kpi-card [dataThrough]="dataThroughIso()" [serviceLine]="badgeLine()" [labels]="labels()" [divisionApplied]="transportsDivisionApplied()" title="Loaded miles" helpKey="transport_volume" [value]="milesCard().value" [unit]="milesCard().unit" [unitHidden]="true" [delta]="milesCard().delta" footnote="Billed miles, patient on board" [caveat]="volumeCaveat()" [loading]="volumeLoading()" [expandable]="!volumeLoading() && !volumeFailed() && !!milesCard().line" [context]="tileContext()">
          @if (volumeLoading()) {
            <app-skeleton height="4.75rem" />
          } @else if (volumeFailed()) {
            <p class="card-problem" role="status">
              We can't load this right now.
              <button emsButton="flat" type="button" (click)="retryVolume()">Try again</button>
            </p>
          } @else if (milesCard().line) {
            <div class="spark" role="img" [attr.aria-label]="milesCard().description">
              <svg class="spark__line" viewBox="0 0 100 30" preserveAspectRatio="none" aria-hidden="true">
                <polyline [attr.points]="milesCard().line" fill="none" stroke="currentColor" stroke-width="2" vector-effect="non-scaling-stroke" />
              </svg>
              @for (mark of milesCard().marks; track $index) {
                <span class="chart-label spark__label" [class.chart-label--current]="$last" [style.left.%]="mark.x" [style.--y]="mark.y">{{ mark.label }}</span>
              }
            </div>
          }
          @if (serviceLine() !== 'ground') {
            <app-segmented-control kpiAction [compact]="true" label="Mileage unit" [options]="mileUnits" [(value)]="mileUnit" />
          }
        </app-kpi-card>

        <app-kpi-card [dataThrough]="dataThroughIso()" [serviceLine]="badgeLine()" [labels]="labels()" title="Clean claim rate" helpKey="clean_claim_rate" [value]="cleanCard().value" [delta]="cleanCard().delta" footnote="First-pass resolution" [caveat]="cleanCaveat()" [loading]="cleanLoading()">
          @if (cleanLoading()) {
            <app-skeleton height="1.5rem" />
          } @else if (cleanFailed()) {
            <p class="card-problem" role="status">
              We can't load this right now.
              <button emsButton="flat" type="button" (click)="retryClean()">Try again</button>
            </p>
          } @else if (cleanCard().percent !== null) {
            <div class="goal" role="img" [attr.aria-label]="cleanCard().description">
              <div class="goal__track"><span class="goal__fill" [style.width.%]="cleanCard().percent"></span><span class="goal__mark" [style.left.%]="goal"></span></div>
              <div class="goal__scale"><span>0%</span><span>Goal {{ goal }}%</span></div>
            </div>
          }
        </app-kpi-card>

        <app-kpi-card [dataThrough]="negotiationsThrough()" [serviceLine]="badgeLine()" [labels]="labels()" [divisionApplied]="negotiationsDivisionApplied()" title="IDR and open negotiations" helpKey="open_negotiations" [value]="negotiationsCard().value" unit="claims" [footnote]="negotiationsCard().footnote" [caveat]="openNowNote" [loading]="negotiationsLoading()">
          @if (negotiationsLoading()) {
            <app-skeleton height="4.75rem" />
          } @else if (negotiationsFailed()) {
            <p class="card-problem" role="status">
              We can't load this right now.
              <button emsButton="flat" type="button" (click)="retryNegotiations()">Try again</button>
            </p>
          } @else if (negotiationsCard().empty) {
            <p class="tracks__empty">{{ noNegotiations() }}</p>
          } @else if (negotiationsCard().tracks.length) {
            <ul class="tracks" aria-label="IDR and open negotiations by group, most claims first">
              @for (track of negotiationsCard().tracks; track track.key) {
                <li class="tracks__row">
                  <span class="tracks__name">
                    @if (track.route; as route) {
                      <a [routerLink]="route.commands" [queryParams]="route.queryParams" [attr.aria-label]="track.linkName">{{ track.name }}</a>
                    } @else {
                      {{ track.name }}
                    }
                  </span>
                  <span class="tracks__figures">{{ track.claims }} · {{ track.balance }}</span>
                </li>
              }
            </ul>
          }
          @if (!negotiationsLoading() && !negotiationsFailed() && !negotiationsThrough()) {
            <app-context-badge class="tracks__badge" [serviceLine]="badgeLine()" [divisionApplied]="negotiationsDivisionApplied()" [labels]="labels()" />
          }
        </app-kpi-card>
        </div>
      </section>

      <app-projection-panel [dataThrough]="dataThroughIso()" [labels]="labels()" [periodsLoading]="periodsLoading()" [providerId]="providerId()" [endPeriod]="endPeriod()" [serviceLine]="serviceLine()" [context]="tileContext()" />
    </main>
  `,
  styles: `
    .dashboard {
      display: flex;
      flex-direction: column;
      gap: 1rem;
      padding: 1.5rem;
    }
    .dashboard__crumbs {
      margin-top: 0.5rem;
    }
    /* The menu wraps under the logo on small screens and brings its own space, so the page starts closer to it. */
    @media (max-width: 899.98px) {
      .dashboard {
        padding-block-start: 0.25rem;
      }
      .dashboard__crumbs {
        margin-top: 0;
      }
    }
    .dashboard__header {
      display: flex;
      flex-wrap: wrap;
      align-items: flex-end;
      justify-content: space-between;
      gap: 1.5rem;
    }
    .dashboard__title h1 {
      margin: 0;
      font-size: var(--ems-font-size-title);
      line-height: var(--ems-line-height-title);
      font-weight: var(--ems-font-weight-heavy);
    }
    .dashboard__subtitle {
      margin: 0.25rem 0 0;
      line-height: var(--ems-line-height-body);
      color: var(--ems-text-muted);
    }
    /* Net cash on the left, the four tiles on the right. The tiles take the height they need and the net cash panel stretches to match, so the spare height goes to its chart. */
    .dashboard__no-access {
      margin: 0;
      padding: 1rem;
      border: 1px solid var(--ems-border, currentColor);
      border-radius: var(--ems-radius-md, 0.5rem);
    }
    .dashboard__overview {
      display: flex;
      align-items: stretch;
      gap: 1rem;
    }
    .dashboard__cash {
      flex: 1 1 0;
      min-width: 0;
    }
    .dashboard__tiles {
      flex: 1 1 0;
      min-width: 0;
      display: grid;
      grid-template-columns: repeat(2, minmax(0, 1fr));
      align-content: start;
      gap: 1rem;
    }
    @media (max-width: 70rem) {
      .dashboard__overview {
        flex-direction: column;
      }
    }
    @media (max-width: 40rem) {
      .dashboard__tiles {
        grid-template-columns: minmax(0, 1fr);
      }
    }
    :host {
      --chart-height: 4.75rem;
    }
    .bars {
      display: flex;
      gap: 0.5rem;
      height: var(--chart-height);
    }
    .bars__col {
      flex: 1;
      min-width: 0;
      display: flex;
      flex-direction: column;
    }
    .bars__track {
      flex: 1;
      display: flex;
      align-items: flex-end;
    }
    .chart-label {
      font-size: var(--ems-font-size-small);
      line-height: var(--ems-line-height-small);
      color: var(--ems-text-muted);
      text-align: center;
      white-space: nowrap;
    }
    .chart-label--current {
      color: var(--ems-text-default);
      font-weight: 600;
    }
    .bars__bar {
      width: 100%;
      border-radius: 2px;
      background: var(--ems-surface-neutral-strong);
    }
    .bars__bar--current {
      background: var(--ems-surface-accent-emerald);
    }
    /* The latest-month split, in full screen only. It scrolls on its own if a narrow screen cannot hold it, and is a keyboard-reachable region when it does. */
    .split {
      flex: none;
      max-width: 100%;
      overflow-x: auto;
      margin-block: 0.5rem;
    }
    .split table {
      border-collapse: collapse;
      font-size: var(--ems-font-size-small);
      font-variant-numeric: tabular-nums;
    }
    .split caption {
      text-align: start;
      color: var(--ems-text-muted);
      padding-block-end: 0.25rem;
    }
    .split th,
    .split td {
      padding: 0.25rem 0.75rem 0.25rem 0;
      text-align: end;
    }
    .split th:first-child {
      text-align: start;
    }
    .card-problem {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0.25rem 0.75rem;
      margin: 0;
      color: var(--ems-text-muted);
      line-height: var(--ems-line-height-body);
    }
    .spark {
      position: relative;
      height: var(--chart-height);
      color: var(--ems-surface-accent-emerald);
    }
    /* The line sits below a strip kept for the figures. The box is stretched, so the figures are plain text laid over it at the same percentages. */
    .spark__line {
      position: absolute;
      inset: 1.25rem 0 0.25rem;
      width: 100%;
      height: calc(100% - 1.5rem);
    }
    .spark__label {
      position: absolute;
      top: calc(1.25rem + var(--y) / 30 * (100% - 1.5rem));
      transform: translate(-50%, -100%);
      /* A halo in the card colour keeps the line from running through the figure. */
      text-shadow: 0 0 3px var(--ems-surface-neutral-elevated), 0 0 3px var(--ems-surface-neutral-elevated), 0 0 2px var(--ems-surface-neutral-elevated);
    }
    .goal__track {
      position: relative;
      height: 0.5rem;
      border-radius: 999px;
      background: var(--ems-surface-neutral-strong);
    }
    .goal__fill {
      display: block;
      height: 100%;
      border-radius: 999px;
      background: var(--ems-surface-accent-emerald);
    }
    .goal__mark {
      position: absolute;
      top: -0.25rem;
      width: 2px;
      height: 1rem;
      background: var(--ems-text-default);
    }
    .goal__scale {
      display: flex;
      justify-content: space-between;
      margin-top: 0.25rem;
      font-size: var(--ems-font-size-small);
      line-height: var(--ems-line-height-small);
      color: var(--ems-text-muted);
    }
    .tracks {
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
      margin: 0;
      padding: 0;
      list-style: none;
      font-size: var(--ems-font-size-small);
      line-height: var(--ems-line-height-small);
    }
    .tracks__row {
      display: flex;
      flex-wrap: wrap;
      justify-content: space-between;
      gap: 0 0.75rem;
      min-width: 0;
    }
    .tracks__name {
      min-width: 0;
      overflow-wrap: anywhere;
    }
    /* A link is at least 24px high (WCAG 2.5.8), and the row lines up with the figures beside it. */
    .tracks__name a {
      display: inline-block;
      min-height: 1.5rem;
      padding-block: 0.125rem;
      color: var(--ems-text-link, inherit);
    }
    .tracks__figures {
      color: var(--ems-text-muted);
      font-variant-numeric: tabular-nums;
      white-space: nowrap;
      padding-block: 0.125rem;
    }
    /* Without a Data Through date the frame draws no foot, so the card keeps its scope statement here. */
    .tracks__badge {
      margin-top: 0.5rem;
    }
    .tracks__empty {
      margin: 0;
      color: var(--ems-text-muted);
      line-height: var(--ems-line-height-body);
    }
  `,
})
export class DashboardComponent {
  private readonly auth = inject(AuthService);
  /** The user is signed in and assigned to this Provider, but their role there does not let them see the dashboard. */
  protected readonly noAccess = computed(() => this.auth.activeProvider() !== null && !this.auth.can('prism.dashboard.view'));
  private readonly netCollections = inject(NetCollectionsService);

  private readonly filters = inject(DashboardFilterContext);
  private readonly freshness = inject(DataFreshnessService);
  private readonly catalog = inject(MetricCatalogService);
  protected readonly divisionKey = this.filters.divisionKey;

  /** The Metrics the dashboard cards show, whose catalog entries say how each treats the Reporting Division filter. */
  private static readonly METRICS = ['net_collections', 'net_cash_projection', 'transport_volume', 'clean_claim_rate', 'open_negotiations'] as const;
  /** The Transports and Loaded miles tiles share one Metric. They are narrowed only when it honors the Division and one is selected. */
  protected readonly transportsDivisionApplied = computed(() => this.divisionKey() !== undefined && this.catalog.honorsDivision('transport_volume'));
  protected readonly pageDivisionApplied = computed(() => this.divisionKey() !== undefined);
  /** Names of the cards that ignore the Division, for the note beside the control. Empty until the catalog loads, so no wrong claim is made early. */
  protected readonly divisionIgnoredBy = computed(() =>
    DashboardComponent.METRICS.flatMap((key) => {
      const metric = this.catalog.metrics().get(key);
      return metric && this.catalog.divisionSupport(key) === 'none' ? [metric.name] : [];
    }),
  );

  protected readonly crumbs = CRUMBS;

  /** The cards that show what is open now, so the period filter does not change them. Empty until the catalog loads. */
  protected readonly periodIgnoredBy = computed(() => namesIgnoringPeriod(DashboardComponent.METRICS.flatMap((key) => this.catalog.metrics().get(key) ?? [])));
  protected readonly mileUnits: readonly SegmentOption<MileUnit>[] = [
    { value: 'statute', label: 'Statute' },
    { value: 'nautical', label: 'Nautical' },
  ];

  // The filters live in DashboardFilterContext so saved views follow the same ones.
  protected readonly mileUnit = this.filters.mileUnit;
  protected readonly serviceLine = this.filters.serviceLine;
  protected readonly period = this.filters.period;
  protected readonly providerName = this.filters.providerName;
  protected readonly providerId = this.filters.providerId;
  protected readonly periodsError = this.filters.periodsError;
  protected readonly periodsLoading = this.filters.periodsLoading;
  protected readonly dataThrough = this.filters.dataThrough;
  protected readonly dataThroughIso = this.filters.dataThroughIso;
  protected readonly badgeLine = computed<'all' | 'air' | 'ground'>(() => (this.serviceLine() === 'both' ? 'all' : this.serviceLine() === 'air' ? 'air' : 'ground'));
  protected readonly labels = this.filters.labels;
  protected readonly endPeriod = this.filters.endPeriod;

  protected retryPeriods(): void {
    this.filters.retryPeriods();
  }

  /** Transports and loaded miles for the six months ending at the chosen period, for the Service Line on screen. One request feeds both tiles. */
  private readonly volume = rxResource<TransportVolumeDto | null, { providerId: string; endPeriod: string; line: 'all' | 'air' | 'ground'; division: string | undefined; rev: number } | null>({
    params: () => {
      const providerId = this.providerId();
      const endPeriod = this.endPeriod();
      const line = this.serviceLine();
      return providerId && endPeriod ? { providerId, endPeriod, line: line === 'both' ? 'all' : line, division: this.divisionKey(), rev: this.freshness.revision() } : null;
    },
    stream: ({ params }) => (params ? this.netCollections.transports(params.providerId, params.endPeriod, 6, params.line, params.division) : of(null)),
  });
  private readonly volumeValue = computed(() => (this.volume.hasValue() ? this.volume.value() : null));
  protected readonly volumeLoading = computed(() => this.periodsLoading() || this.volume.isLoading());
  protected readonly volumeFailed = computed(() => this.volume.error() !== undefined);
  protected readonly transportsCard = computed(() => toTransportsCard(this.volumeValue()));
  /** What the tiles cover, said when one is full screen and the page filters are out of sight. */
  protected readonly tileContext = computed(() =>
    frameContext(this.filters.periods().find((p) => p.value === this.endPeriod())?.label ?? '', { air: 'Air', ground: 'Ground', both: 'Air and ground' }[this.serviceLine()]),
  );
  protected readonly milesCard = computed(() => toMilesCard(this.volumeValue(), this.serviceLine() === 'ground' ? 'statute' : this.mileUnit()));
  protected readonly volumeCaveat = computed(() => (this.volumeValue()?.periodOpen ? 'This month is still open, so counts may rise.' : ''));

  protected readonly goal = CLEAN_CLAIM_GOAL;

  /** The clean claim rate for the six months up to the chosen period. The warehouse table is not split by Service Line, so the toggle does not change it. */
  private readonly clean = rxResource<CleanClaimRateDto | null, { providerId: string; endPeriod: string; rev: number } | null>({
    params: () => {
      const providerId = this.providerId();
      const endPeriod = this.endPeriod();
      return providerId && endPeriod ? { providerId, endPeriod, rev: this.freshness.revision() } : null;
    },
    stream: ({ params }) => (params ? this.netCollections.cleanClaims(params.providerId, params.endPeriod, 6) : of(null)),
  });
  protected readonly cleanLoading = computed(() => this.periodsLoading() || this.clean.isLoading());
  protected readonly cleanFailed = computed(() => this.clean.error() !== undefined);
  protected readonly cleanCard = computed(() => toCleanClaimCard(this.clean.hasValue() ? this.clean.value() : null, this.endPeriod()));
  protected readonly cleanCaveat = computed(() =>
    [this.cleanCard().latestNote, this.serviceLine() === 'both' ? '' : 'Covers all service lines: the data is not split by air or ground.'].filter(Boolean).join(' '),
  );

  private readonly http = inject(HttpClient);
  /** Open negotiations by configured group (a track or one step of a track): what is open on the newest trip load for the Service Line and Reporting Division on screen. It takes no period. */
  private readonly negotiationsResource = rxResource<OpenNegotiationsDto | null, { providerId: string; line: 'all' | 'air' | 'ground'; division: string | undefined; rev: number } | null>({
    params: () => {
      const providerId = this.providerId();
      const line = this.serviceLine();
      return providerId ? { providerId, line: line === 'both' ? 'all' : line, division: this.divisionKey(), rev: this.freshness.revision() } : null;
    },
    stream: ({ params }) => (params ? fetchOpenNegotiations(this.http, params.providerId, params.line, params.division) : of(null)),
  });
  private readonly negotiationsValue = computed(() => (this.negotiationsResource.hasValue() ? this.negotiationsResource.value() : null));
  protected readonly negotiationsLoading = computed(() => this.negotiationsResource.isLoading());
  protected readonly negotiationsFailed = computed(() => this.negotiationsResource.error() !== undefined);
  protected readonly negotiationsCard = computed(() => toNegotiationsCard(this.negotiationsValue()));
  /** The load date the open negotiations answer gives, or none: another table's date is never shown for it. */
  protected readonly negotiationsThrough = computed(() => this.negotiationsValue()?.dataThrough ?? null);
  protected readonly negotiationsDivisionApplied = computed(() => this.divisionKey() !== undefined && this.catalog.honorsDivision('open_negotiations'));
  /** Names the Service Line and division that narrowed an empty answer, the way the widgets do. */
  protected readonly noNegotiations = computed(() =>
    noNegotiationsText({
      line: this.filters.showServiceLineToggle() ? this.badgeLine() : null,
      divisionApplied: this.negotiationsDivisionApplied(),
      divisionName: this.filters.selectedDivisionName(),
      labels: this.labels(),
    }),
  );
  protected readonly openNowNote = OPEN_NOW_NOTE;

  protected retryNegotiations(): void {
    this.negotiationsResource.reload();
  }

  protected retryClean(): void {
    this.clean.reload();
  }

  protected retryVolume(): void {
    this.volume.reload();
  }
}
