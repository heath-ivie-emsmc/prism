import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { EmsmcTableDirective } from '@ems-management-consultants/ui';
import { CATEGORY_OVERLAP_NOTE, FILING_ESTIMATE_NOTE, SummaryView, toSummary } from './attention';
import { AttentionCountsDto } from './attention.service';

/**
 * The summary above the claims list: the denial rate, the top denial reasons, the claim categories and the filing bands for the month.
 * Aggregates only. Denial reasons are warehouse text and are bound as text, never as HTML. Nothing here is stored by the browser.
 * The categories overlap (a claim can be denied and on hold), so they are shown as separate counts and never added up. The filing bands are estimates.
 */
@Component({
  selector: 'app-attention-summary',
  imports: [EmsmcTableDirective],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (summary(); as s) {
      <section class="app-panel summary" aria-labelledby="summary-title">
        <h2 id="summary-title">Summary, {{ periodLabel() }}</h2>

        <div class="summary__grid">
          <div class="summary__block summary__rate">
            <h3>Denial rate</h3>
            @if (s.deniedRate; as rate) {
              <p class="summary__figure">{{ rate }}</p>
              <p class="summary__note">Denied claims as a share of all claims in the period.</p>
            } @else {
              <p class="summary__figure">No claims</p>
              <p class="summary__note">There are no claims in this period, so there is no rate.</p>
            }
          </div>

          <div class="summary__block">
            <h3 id="reasons-title">Top denial reasons</h3>
            @if (s.reasons.length) {
              <table emsmcTable density="compact" class="summary__table" aria-labelledby="reasons-title">
                <thead>
                  <tr>
                    <th scope="col">Reason</th>
                    <th scope="col" data-align="end">Claims</th>
                    <th scope="col" data-align="end">Balance due</th>
                  </tr>
                </thead>
                <tbody>
                  @for (row of s.reasons; track row.key) {
                    <tr>
                      <th scope="row">{{ row.name }}</th>
                      <td data-align="end">{{ row.count }}</td>
                      <td data-align="end">{{ row.balance }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            } @else {
              <p class="summary__note">No denied claims in this period.</p>
            }
          </div>

          <div class="summary__block">
            <h3 id="categories-title">Claim categories</h3>
            <table emsmcTable density="compact" class="summary__table" aria-labelledby="categories-title">
              <thead>
                <tr>
                  <th scope="col">Category</th>
                  <th scope="col" data-align="end">Claims</th>
                  <th scope="col" data-align="end">Balance due</th>
                </tr>
              </thead>
              <tbody>
                @for (row of s.categories; track row.key) {
                  <tr>
                    <th scope="row">{{ row.name }}</th>
                    <td data-align="end">{{ row.count }}</td>
                    <td data-align="end">{{ row.balance }}</td>
                  </tr>
                }
              </tbody>
            </table>
            <p class="summary__note">{{ overlapNote }}</p>
          </div>

          <div class="summary__block">
            <h3 id="bands-title">Filing deadlines (estimated)</h3>
            <table emsmcTable density="compact" class="summary__table" aria-labelledby="bands-title">
              <thead>
                <tr>
                  <th scope="col">Time left to file</th>
                  <th scope="col" data-align="end">Claims</th>
                  <th scope="col" data-align="end">Balance due</th>
                </tr>
              </thead>
              <tbody>
                @for (row of s.filingBands; track row.key) {
                  <tr>
                    <th scope="row">{{ row.name }}</th>
                    <td data-align="end">{{ row.count }}</td>
                    <td data-align="end">{{ row.balance }}</td>
                  </tr>
                }
              </tbody>
            </table>
            <p class="summary__note">{{ estimateNote }} Counts are of claims that are denied, on hold or in collections.</p>
          </div>
        </div>
      </section>
    }
  `,
  styles: `
    :host {
      display: block;
    }
    .summary {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }
    h2 {
      margin: 0;
      font-size: var(--emsmc-font-size-heading);
      line-height: var(--emsmc-line-height-heading);
      font-weight: var(--emsmc-font-weight-heavy);
      overflow-wrap: anywhere;
    }
    h3 {
      margin: 0 0 0.5rem;
      font-size: var(--emsmc-font-size-body);
      line-height: var(--emsmc-line-height-body);
      font-weight: var(--emsmc-font-weight-bold);
    }
    .summary__grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(min(100%, 19rem), 1fr));
      gap: 1.25rem 1.5rem;
      align-items: start;
    }
    .summary__block {
      min-width: 0;
    }
    .summary__figure {
      margin: 0;
      font-size: var(--emsmc-font-size-title);
      line-height: var(--emsmc-line-height-title);
      font-weight: var(--emsmc-font-weight-heavy);
    }
    .summary__note {
      margin: 0.5rem 0 0;
      color: var(--emsmc-text-muted);
      font-size: var(--emsmc-font-size-small);
      line-height: var(--emsmc-line-height-small);
      overflow-wrap: anywhere;
    }
    .summary__rate .summary__note {
      margin-top: 0.25rem;
    }
    .summary__table {
      --emsmc-table-cell-white-space: normal;
      --emsmc-table-font-size: var(--emsmc-font-size-small);
      --emsmc-table-cell-padding: var(--emsmc-padding-xs) var(--emsmc-padding-sm);
      font-variant-numeric: tabular-nums;
    }
    .summary__table th,
    .summary__table td {
      vertical-align: top;
    }
    @media (max-width: 400px) {
      .summary__table {
        --emsmc-table-cell-padding: var(--emsmc-padding-xs);
      }
    }
    /* The figure columns keep their heading on one line, so the text column gets the rest and its words wrap at spaces, not inside a word. */
    .summary__table thead th[data-align='end'],
    .summary__table td[data-align='end'] {
      --emsmc-table-cell-white-space: nowrap;
    }
    .summary__table tbody th {
      font-weight: var(--emsmc-font-weight-regular, normal);
      overflow-wrap: anywhere;
    }
  `,
})
export class AttentionSummaryComponent {
  readonly counts = input<AttentionCountsDto | null>(null);
  readonly periodLabel = input('');

  protected readonly overlapNote = CATEGORY_OVERLAP_NOTE;
  protected readonly estimateNote = FILING_ESTIMATE_NOTE;
  protected readonly summary = computed<SummaryView | null>(() => toSummary(this.counts()));
}
