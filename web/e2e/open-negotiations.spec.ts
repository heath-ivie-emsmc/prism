import { mkdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { HOSTILE_NAME, expect, test } from './fixtures';
import { REPORT_DIR, openDashboardNegotiations, openMetricView, openOpenNegotiations } from './support';

const card = (page: import('@playwright/test').Page) => page.locator('app-kpi-card', { hasText: 'IDR and open negotiations' });
const shot = async (target: import('@playwright/test').Page | import('@playwright/test').Locator, name: string) => {
  mkdirSync(REPORT_DIR, { recursive: true });
  await target.screenshot({ path: join(REPORT_DIR, `open-negotiations-${name}.png`) });
};

test.describe('open negotiations', () => {
  test('the dashboard card shows the real total and each group by count with its balance due, with the stamp, badge and help', async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 1000 });
    await openDashboardNegotiations(page);

    await expect(card(page).locator('.kpi__value')).toHaveText(/31\s*claims/);
    await expect(card(page)).toContainText('$443,661.25 balance due');
    await expect(card(page).locator('.tracks__name')).toHaveText(['Open Negotiation Submitted', 'IDR Submitted', 'Notice of Offer Received', 'Balance Billing Appeal']);
    await expect(card(page).locator('.tracks__figures').first()).toHaveText('14 claims · $186,420.75');
    await expect(card(page)).toContainText('The period does not apply');
    await expect(card(page)).toContainText('Data through');
    await expect(card(page).locator('app-context-badge')).toContainText('Air');
    await expect(card(page).getByRole('button', { name: /What these numbers mean/ })).toBeVisible();
    await expect(card(page).locator('.dots')).toHaveCount(0);
    await expect(page.locator('app-filter-bar .filters__note')).toHaveText('Period not applied to IDR and open negotiations: it shows what is open now.');
    await expect(page.locator('app-filter-bar').getByRole('combobox', { name: 'Period' })).toHaveAccessibleDescription('Period not applied to IDR and open negotiations: it shows what is open now.');
    await shot(card(page), 'card-data');
  });

  test('a group opens its claim list with the crumbs Dashboard, IDR and open negotiations and the group, which survive a reload', async ({ page }) => {
    await openDashboardNegotiations(page);

    await card(page).getByRole('link', { name: 'View the claims in Open Negotiation Submitted' }).click();
    await expect(page).toHaveURL(/\/dashboard\/needs-attention\?check=open_negotiations&track=idr-claim-processing--open-negotiation-submitted&line=air$/);
    const rows = page.locator('app-open-negotiation-claims tbody tr');
    await expect(rows).toHaveCount(4);
    const crumbs = page.locator('app-needs-attention ems-breadcrumbs');
    await expect(crumbs).toContainText('Dashboard');
    await expect(crumbs).toContainText('IDR and open negotiations');
    await expect(crumbs).toContainText('Open Negotiation Submitted');

    await page.reload();
    await expect(rows).toHaveCount(4);
    await expect(crumbs).toContainText('Open Negotiation Submitted');
    await expect(page.locator('app-needs-attention ems-breadcrumbs a', { hasText: 'IDR and open negotiations' })).toHaveAttribute('href', '/dashboard/metrics/open_negotiations?line=air');
  });

  test('the claim list shows every column, keeps warehouse text literal, pages and downloads a CSV', async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 1000 });
    await openOpenNegotiations(page);

    await expect(page.locator('app-open-negotiation-claims thead th')).toHaveText(['Claim', 'Payer', 'Track', 'Step', 'Last action date', 'Base location', 'Balance due']);
    const first = page.locator('app-open-negotiation-claims tbody tr').first();
    await expect(first.locator('td').nth(1)).toHaveText('IDR Claim Processing');
    await expect(first.locator('td').nth(2)).toHaveText('Open Negotiation Submitted');
    await expect(first.locator('td').nth(3)).toHaveText('11/18/2026');
    await expect(first.locator('td').nth(4)).toHaveText('Sky Harbor base');
    for (const text of ['RW-771', 'Service date 09/14/2026', 'AETNA', 'Commercial', 'Sky Harbor base', 'IDR Claim Processing', 'Open Negotiation Submitted', '11/18/2026', '$42,850.50']) {
      await expect(first).toContainText(text);
    }
    await expect(page.locator('app-open-negotiation-claims tbody tr').nth(1)).toContainText(HOSTILE_NAME);
    await expect(page.locator('app-open-negotiation-claims tbody img')).toHaveCount(0);
    await expect(page.locator('app-open-negotiation-claims ems-pagination')).toHaveCount(1);
    await expect(page.locator('app-needs-attention ems-select')).toHaveCount(0);
    await expect(page.locator('app-open-negotiation-claims app-context-badge')).toHaveText('Air · All bases');
    await shot(page, 'claim-list');

    const download = page.waitForEvent('download');
    await page.getByRole('button', { name: /^Download CSV for IDR and open negotiations: Open Negotiation Submitted/ }).click();
    const file = await download;
    expect(file.suggestedFilename()).toBe('prism-needs-attention-open-negotiations-2026-11-22.csv');
    expect(readFileSync((await file.path())!, 'utf8')).toContain('"Claim"');
  });

  test('the IDR and open negotiations crumb opens the table, A to Z with the total last, each group linked to its claims', async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 1000 });
    await openOpenNegotiations(page);
    await page.locator('app-needs-attention ems-breadcrumbs a', { hasText: 'IDR and open negotiations' }).click();
    await page.locator('app-metric-view table').waitFor();

    const heads = page.locator('app-metric-view tbody th');
    await expect(heads).toHaveText(['Balance Billing Appeal', 'IDR Submitted', 'Notice of Offer Received', 'Open Negotiation Submitted', 'All groups']);
    await expect(heads.last().locator('a')).toHaveCount(0);
    await expect(page.locator('app-metric-view').getByRole('link', { name: 'View the claims in Notice of Offer Received' })).toHaveAttribute('href', /check=open_negotiations&track=idr-claim-processing--notice-of-offer-received/);
    await shot(page, 'table');
  });

  test('a user without the claims permission sees the figures with no links', async ({ page }) => {
    await openDashboardNegotiations(page, 'noLinks');

    await expect(card(page).locator('.tracks__row')).toHaveCount(4);
    await expect(card(page).locator('.tracks a')).toHaveCount(0);
  });

  test('with no claims in any configured group the card says "No open negotiations", not a blank or a dash', async ({ page }) => {
    await page.setViewportSize({ width: 1440, height: 1000 });
    await openDashboardNegotiations(page, 'empty');

    await expect(card(page).locator('.tracks__empty')).toHaveText(/^No open negotiations or IDR claims\b/);
    await expect(card(page).locator('.kpi__value')).toHaveText(/0\s*claims/);
    await shot(card(page), 'card-empty');
  });

  test('a failed load says so calmly with a retry, and never shows server text', async ({ page }) => {
    await openDashboardNegotiations(page, 'fail');

    await expect(card(page).locator('.card-problem')).toContainText("We can't load this right now");
    await expect(card(page)).not.toContainText('secret.internal');
  });

  test('the metric page draws the table for open negotiations', async ({ page }) => {
    await openMetricView(page, 'open_negotiations', 'line=air');

    await expect(page.locator('app-metric-view table caption')).toHaveText('IDR and open negotiations by group');
  });
});
