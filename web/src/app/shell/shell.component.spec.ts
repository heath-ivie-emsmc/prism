import { HarnessLoader } from '@angular/cdk/testing';
import { TestbedHarnessEnvironment } from '@angular/cdk/testing/testbed';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { EmsmcThemeService, provideEmsmcUi } from '@ems-management-consultants/ui/setup';
import { EmsmcMenuHarness, EmsmcNavBarHarness } from '@ems-management-consultants/ui/testing';
import { AuthService } from '../auth/auth.service';
import { BROWSER_NAVIGATE } from '../auth/browser-navigation';
import { DashboardComponent } from '../dashboard/dashboard.component';
import { ShellComponent } from './shell.component';

describe('ShellComponent', () => {
  let navigate: ReturnType<typeof vi.fn>;
  let root: HTMLElement;
  let loader: HarnessLoader;

  beforeEach(async () => {
    navigate = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideEmsmcUi(),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([
          { path: '', component: ShellComponent, children: [{ path: 'dashboard', component: DashboardComponent }] },
        ]),
        { provide: BROWSER_NAVIGATE, useValue: navigate },
      ],
    });
    TestBed.inject(AuthService).refreshMe().subscribe();
    TestBed.inject(HttpTestingController)
      .expectOne('/api/v1/me')
      .flush({ userName: 'jdoe', displayName: 'Jane Doe', providers: [], permissions: [] });

    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/dashboard');
    harness.detectChanges();
    root = harness.fixture.nativeElement as HTMLElement;
    loader = TestbedHarnessEnvironment.loader(harness.fixture);
  });

  it('shows the navigation, the signed-in user and the dashboard header', async () => {
    const nav = await loader.getHarness(EmsmcNavBarHarness.with({ label: 'Primary' }));
    expect(await nav.getTabLabels()).toContain('Dashboard');
    expect(root.querySelector('button[emsmc-profile]')?.getAttribute('aria-label')).toContain('Jane Doe');
    expect(root.querySelector('app-dashboard h1')?.textContent).toContain('Acme Air Care');
  });

  it('starts with a skip link that moves focus to the main region', async () => {
    const link = root.querySelector<HTMLAnchorElement>('a.skip-link')!;
    expect(await loader.getHarnessOrNull(EmsmcNavBarHarness.with({ ancestor: 'header' }))).not.toBeNull();
    expect(link.textContent).toContain('Skip to main content');
    expect(root.querySelector('a, button')).toBe(link);

    document.body.append(root);
    link.click();

    expect(document.activeElement?.tagName).toBe('MAIN');
    root.remove();
  });

  it('signs out through the API', async () => {
    const account = await loader.getHarness(EmsmcMenuHarness.with({ selector: 'button[emsmc-profile]' }));
    await account.clickItem('Sign out');

    expect(navigate).toHaveBeenCalledWith('/api/auth/sso/logout');
  });

  it('cycles the theme through system, light and dark', () => {
    const theme = TestBed.inject(EmsmcThemeService);
    theme.setColorMode('system');
    const toggle = root.querySelector<HTMLButtonElement>('button[aria-label^="Theme"]')!;

    toggle.click();
    expect(theme.colorMode()).toBe('e2-light');
    toggle.click();
    expect(theme.colorMode()).toBe('e2-dark');
    toggle.click();
    expect(theme.colorMode()).toBe('system');
  });
});
