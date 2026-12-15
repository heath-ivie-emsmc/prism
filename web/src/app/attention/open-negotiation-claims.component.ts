import { LiveAnnouncer } from '@angular/cdk/a11y';
import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { EmsButtonDirective, EmsChipComponent, EmsIconComponent, EmsMessageComponent, EmsPageChange, EmsPaginationComponent } from '@ems-management-consultants/ui';
import { of } from 'rxjs';
import { DashboardFilterContext } from '../dashboard/dashboard-filter-context';
import { saveBlob } from '../saved-views/view-image';
import { ContextBadgeComponent } from '../shared/context-badge.component';
import { FreshnessStampComponent } from '../shared/freshness-stamp.component';
import { LoadProblemComponent } from '../shared/load-problem.component';
import { SkeletonComponent } from '../shared/skeleton.component';
import { AttentionService } from './attention.service';
import {
  NegotiationClaimsDto,
  NegotiationRowView,
  NegotiationsQuery,
  isTooManyClaims,
  negotiationsCount,
  negotiationsDownloadFailureMessage,
  negotiationsHeading,
  negotiationsScopeNote,
  negotiationsTooManyMessage,
  negotiationsUnavailable,
  toNegotiationRow,
} from './open-negotiations';

interface NegotiationsParams extends NegotiationsQuery {
  readonly page: number;
  readonly pageSize: number;
}

/**
 * The open negotiations Attention Check: the claims in one negotiation group (a configured track or one step of a track) on the newest trip load. The filters come from the address the server-built
 * link opened; the names shown come from the response. Rows are PHI: the parent shows this only to a user with the claims permission, and the API audits every read.
 */
@Component({
  selector: 'app-open-negotiation-claims',
  imports: [ContextBadgeComponent, EmsButtonDirective, EmsChipComponent, EmsIconComponent, EmsMessageComponent, EmsPaginationComponent, FreshnessStampComponent, LoadProblemComponent, SkeletonComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="app-panel claims" aria-labelledby="negotiations-title">
      <header class="claims__header">
        <div class="claims__heading">
          <h2 id="negotiations-title">{{ heading() }}</h2>
          @if (countText()) {
            <ems-chip size="md" state="neutral">{{ countText() }}</ems-chip>
          }
        </div>
        <div class="claims__actions">
          <button emsButton="flat" fab color="neutral" type="button" [disabled]="!canDownload()" [attr.aria-label]="downloadLabel()" [title]="downloadLabel()" [attr.aria-busy]="downloading()" (click)="download()">
            <ems-icon name="download" />
          </button>
        </div>
      </header>

      <div class="claims__scope">
        <app-freshness-stamp [dataThrough]="dataThroughIso()" />
        <app-context-badge [serviceLine]="badgeLine()" [divisionApplied]="!!division()" [divisionKey]="division() ?? undefined" [divisionName]="divisionName() || undefined" [labels]="labels()" />
        <p class="claims__note">{{ scopeNote() }}</p>
      </div>

      @if (tooManyText()) {
        <ems-message state="neutral">{{ tooManyText() }}</ems-message>
      } @else if (loadError() !== undefined) {
        <app-load-problem [error]="loadError()" subject="the open negotiation claims" (retry)="retry()" />
      } @else if (loading() && !dto()) {
        <span class="cdk-visually-hidden" role="status">Loading open negotiation claims</span>
        <div class="claims__skeleton" aria-hidden="true">
          <app-skeleton height="3rem" />
          <app-skeleton height="3rem" />
        </div>
      } @else if (unavailableText()) {
        <ems-message state="neutral">{{ unavailableText() }}</ems-message>
      } @else {
        <div class="table-wrap" role="region" tabindex="0" aria-labelledby="negotiations-title">
          <table class="table">
            <caption class="cdk-visually-hidden">{{ heading() }}. Claims open in this group on the newest load, largest balance due first.</caption>
            <thead>
              <tr>
                <th scope="col">Claim</th>
                <th scope="col">Payer</th>
                <th scope="col">{{ labels().reportingDivision }}</th>
                <th scope="col">Track and step</th>
                <th scope="col">Last action</th>
                <th scope="col" class="num">Balance due</th>
              </tr>
            </thead>
            <tbody>
              @for (row of rows(); track row.id) {
                <tr>
                  <th scope="row" class="cell">
                    <span class="cell__main">{{ row.claimRef }}</span>
                    <span class="cell__sub">Service date {{ row.serviceDate }}</span>
                  </th>
                  <td class="cell">
                    <span class="cell__main">{{ row.payer }}</span>
                    <span class="cell__sub">{{ row.payerCategory }}</span>
                  </td>
                  <td class="cell">{{ row.division }}</td>
                  <td class="cell">
                    <span class="cell__main">{{ row.track }}</span>
                    <span class="cell__sub">Step: {{ row.step }}</span>
                  </td>
                  <td class="cell">{{ row.lastAction }}</td>
                  <td class="num">{{ row.balance }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <footer class="claims__footer">
          <p class="claims__note">Sorted by balance due, largest first. Balance due is what is still owed. Showing {{ rows().length }} of {{ total() }} claims.</p>
          <ems-pagination itemLabel="claims" label="Open negotiation pages" [length]="total()" [page]="page()" [pageSize]="pageSize()" (changed)="changePage($event)" />
        </footer>
      }
    </section>
  `,
  styles: `
    .claims {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    .claims__header {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 0.75rem 1.5rem;
    }
    .claims__heading,
    .claims__actions {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 0.75rem;
      min-width: 0;
    }
    h2 {
      margin: 0;
      font-size: var(--ems-font-size-heading);
      line-height: var(--ems-line-height-heading);
      font-weight: var(--ems-font-weight-heavy);
      overflow-wrap: anywhere;
    }
    .claims__scope {
      display: flex;
      flex-direction: column;
      gap: 0.25rem;
    }
    .claims__skeleton {
      display: flex;
      flex-direction: column;
      gap: 0.5rem;
    }
    .claims__note {
      margin: 0;
      color: var(--ems-text-muted);
      font-size: var(--ems-font-size-small);
      line-height: var(--ems-line-height-body);
      overflow-wrap: anywhere;
    }
    .claims__footer {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
    }
    .table-wrap {
      overflow-x: auto;
      border: 1px solid var(--ems-border-neutral-subtle);
      border-radius: var(--ems-corner-md);
    }
    .table {
      width: 100%;
      min-width: 52rem;
      border-collapse: collapse;
    }
    .table th,
    .table td {
      padding: 0.75rem 1rem;
      text-align: left;
      vertical-align: middle;
      border-bottom: 1px solid var(--ems-border-neutral-subtle);
      line-height: var(--ems-line-height-body);
    }
    .table thead th {
      font-weight: var(--ems-font-weight-bold);
    }
    .table tbody th {
      font-weight: var(--ems-font-weight-regular, normal);
    }
    .table tr:last-child th,
    .table tr:last-child td {
      border-bottom: 0;
    }
    .table .num {
      text-align: right;
      font-variant-numeric: tabular-nums;
      white-space: nowrap;
    }
    .cell {
      min-width: 0;
      overflow-wrap: anywhere;
    }
    .cell__main,
    .cell__sub {
      display: block;
      overflow-wrap: anywhere;
    }
    .cell__sub {
      color: var(--ems-text-muted);
      font-size: var(--ems-font-size-small);
    }
  `,
})
export class OpenNegotiationClaimsComponent {
  private readonly attention = inject(AttentionService);
  private readonly announcer = inject(LiveAnnouncer);
  /** The Provider's Label for the Reporting Division, for the column, the note and the advice. */
  protected readonly labels = inject(DashboardFilterContext).labels;

  readonly providerId = input.required<string>();
  /** A group key (carried in the `track` parameter) already checked by the page, or empty when the address had none. */
  readonly track = input.required<string>();
  /** Air or ground from the link, or null for every Service Line. */
  readonly line = input<'air' | 'ground' | null>(null);
  /** A Reporting Division key already checked by the page, or null for every division. */
  readonly division = input<string | null>(null);

  /** Nothing is asked without an active Provider or a track. */
  private readonly query = computed<NegotiationsQuery | null>(() => {
    const providerId = this.providerId();
    const track = this.track();
    return providerId && track ? { providerId, track, line: this.line(), division: this.division() } : null;
  });

  /** Back to the first page whenever the filters change. */
  protected readonly page = linkedSignal<NegotiationsQuery | null, number>({ source: () => this.query(), computation: () => 1 });
  protected readonly pageSize = signal(25);

  private readonly resource = rxResource<NegotiationClaimsDto | null, NegotiationsParams | null>({
    params: () => {
      const query = this.query();
      return query ? { ...query, page: this.page(), pageSize: this.pageSize() } : null;
    },
    stream: ({ params }) => (params ? this.attention.negotiations(params, params.page, params.pageSize) : of(null)),
  });

  /** The newest response, read by the review page for the track name in its breadcrumb trail. */
  readonly dto = computed(() => (this.resource.hasValue() ? this.resource.value() : null));
  protected readonly loading = computed(() => this.resource.isLoading());
  protected readonly loadError = computed<unknown>(() => this.resource.error());
  protected readonly rows = computed<readonly NegotiationRowView[]>(() => (this.dto()?.claims ?? []).map(toNegotiationRow));
  protected readonly total = computed(() => this.dto()?.total ?? 0);
  protected readonly heading = computed(() => negotiationsHeading(this.dto()));
  protected readonly countText = computed(() => negotiationsCount(this.dto()));
  protected readonly scopeNote = computed(() => negotiationsScopeNote(this.dto()));
  /** The division the API says it applied, by its warehouse name (text only). */
  protected readonly divisionName = computed(() => this.dto()?.divisionName ?? '');
  /** The Service Line the API says it applied, or the one asked for until it answers. */
  protected readonly badgeLine = computed<'all' | 'air' | 'ground'>(() => {
    const line = this.dto()?.serviceLine ?? this.line();
    return line === 'air' || line === 'ground' ? line : 'all';
  });
  /** The trip table's Data Through, else the newest load's date. */
  protected readonly dataThroughIso = computed(() => this.dto()?.dataThrough ?? this.dto()?.snapshotDate ?? null);
  protected readonly unavailableText = computed(() => negotiationsUnavailable(this.dto(), !!this.query()));
  /** Set when the API refused the list as over 10,000 claims: a limit, not a load problem, so it says how to narrow the list instead of offering a retry. */
  protected readonly tooManyText = computed(() => (isTooManyClaims(this.loadError()) ? negotiationsTooManyMessage(!!this.division(), this.labels().reportingDivision) : ''));

  protected readonly downloading = signal(false);
  protected readonly canDownload = computed(() => !this.downloading() && this.total() > 0);
  protected readonly downloadLabel = computed(() => `Download CSV for ${this.heading()} (${this.total()})`);

  protected changePage(change: EmsPageChange): void {
    this.page.set(change.page);
    this.pageSize.set(change.pageSize);
  }

  protected download(): void {
    const query = this.query();
    if (!query || this.downloading()) return;
    this.downloading.set(true);
    this.attention.exportNegotiations(query).subscribe({
      next: (file) => {
        saveBlob(file.blob, file.fileName);
        this.downloading.set(false);
        this.announcer.announce(`Downloaded ${file.fileName}`, 'polite');
      },
      error: (error: unknown) => {
        this.downloading.set(false);
        this.announcer.announce(negotiationsDownloadFailureMessage(error, !!query.division, this.labels().reportingDivision), 'assertive');
      },
    });
  }

  protected retry(): void {
    this.resource.reload();
  }
}
