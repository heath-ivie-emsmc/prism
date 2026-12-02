import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import {
  EmsmcButtonDirective,
  EmsmcIconComponent,
  EmsmcLogoComponent,
  EmsmcNavBarComponent,
  EmsmcNavLogoDirective,
  EmsmcNavTabDirective,
  EmsmcNavTrailingDirective,
  EmsmcProfileComponent,
  EmsmcMenuComponent,
  EmsmcMenuItemDirective,
  EmsmcMenuTriggerDirective,
} from '@ems-management-consultants/ui';
import { EmsmcThemeService } from '@ems-management-consultants/ui/setup';
import { AuthService } from '../auth/auth.service';
import { DataUpdatedNoticeComponent } from '../shared/data-updated-notice.component';

import { providerLogo as findProviderLogo } from './provider-logo';

type ColorModePreference = 'system' | 'e2-light' | 'e2-dark';

const NEXT_MODE: Readonly<Record<string, ColorModePreference>> = {
  system: 'e2-light',
  'e2-light': 'e2-dark',
  'e2-dark': 'system',
};

const MODE_ICON: Readonly<Record<string, string>> = {
  system: 'brightness_auto',
  'e2-light': 'light_mode',
  'e2-dark': 'dark_mode',
};

const MODE_LABEL: Readonly<Record<string, string>> = {
  system: 'System',
  'e2-light': 'Light',
  'e2-dark': 'Dark',
};

/** Signed-in frame: top navigation, profile and theme, around the routed page. */
@Component({
  selector: 'app-shell',
  imports: [EmsmcButtonDirective, EmsmcIconComponent, EmsmcLogoComponent, EmsmcMenuComponent, EmsmcMenuItemDirective, EmsmcMenuTriggerDirective, EmsmcNavBarComponent, EmsmcNavLogoDirective, EmsmcNavTabDirective, EmsmcNavTrailingDirective, EmsmcProfileComponent, DataUpdatedNoticeComponent, RouterLink, RouterLinkActive, RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a class="skip-link" href="#main" (click)="skipToMain($event)">Skip to main content</a>
    <header>
    <emsmc-nav-bar label="Primary" [wrapBelow]="900" logoInset="page">
      <a emsmcNavLogo class="shell__brand" routerLink="/dashboard" [attr.aria-label]="providerName() + ' home'">
        @if (providerLogo(); as logo) {
          <!-- On a plate so a logo stays readable in any color mode: light for a logo drawn for a white page, dark for a white logo. The link carries the name, so the image has no alt. -->
          <span class="shell__logo-plate" [class.shell__logo-plate--dark]="logo.plate === 'dark'"><img class="shell__logo" [src]="logo.url" alt="" /></span>
        } @else {
          <span class="shell__brand-name">{{ providerName() }}</span>
        }
      </a>
      <a emsmcNavTab module routerLink="/dashboard">
        <emsmc-icon name="show_chart" size="sm" />
        Prism
      </a>
      <a emsmcNavTab routerLink="/dashboard" routerLinkActive #dashboardLink="routerLinkActive" [active]="dashboardLink.isActive">
        <emsmc-icon name="dashboard" size="sm" />
        Dashboard
      </a>
      <!-- Placeholders for the next slices. Disabled, so nothing pretends to work yet. -->
      <button emsmcNavTab type="button" disabled title="Coming soon">
        <emsmc-icon name="Document" size="sm" />
        Reports
      </button>
      <a emsmcNavTab routerLink="/saved-views" routerLinkActive #viewsLink="routerLinkActive" [active]="viewsLink.isActive">
        <emsmc-icon name="filter_none" size="sm" />
        Saved views
      </a>
      @if (isInternal()) {
        <a emsmcNavTab routerLink="/admin" routerLinkActive #adminLink="routerLinkActive" [active]="adminLink.isActive">
          <emsmc-icon name="admin_panel_settings" size="sm" />
          Admin
        </a>
      }
      <span emsmcNavTrailing class="shell__trailing">
        <button emsmcButton="flat" fab color="neutral" type="button" [attr.aria-label]="'Theme: ' + themeLabel()" [title]="'Theme: ' + themeLabel()" (click)="cycleTheme()">
          <emsmc-icon [name]="themeIcon()" />
        </button>
        <button emsmcButton="flat" fab color="neutral" type="button" disabled aria-label="Notifications" title="Coming soon">
          <emsmc-icon name="Bell" />
        </button>
        <!-- eslint-disable-next-line @angular-eslint/template/elements-content -- emsmc-profile renders its own content and accessible name from [name] -->
        <button emsmc-profile type="button" [name]="displayName()" [emsmcMenuTriggerFor]="account"></button>
        <emsmc-menu #account>
          <a emsmcMenuItem routerLink="/settings">Settings</a>
          <button emsmcMenuItem type="button" (click)="signOut()">Sign out</button>
        </emsmc-menu>
      </span>
    </emsmc-nav-bar>
    </header>
    <app-data-updated-notice />
    <router-outlet />
    <footer class="shell__footer">
      <span class="shell__powered">Powered by</span>
      <emsmc-logo variant="emsmc" size="sm" />
    </footer>
  `,
  styles: `
    /* Off screen until it has keyboard focus, then the first thing on the page (WCAG 2.4.1). */
    .skip-link {
      position: absolute;
      left: 0.5rem;
      top: -4rem;
      z-index: 1000;
      padding: 0.75rem 1rem;
      border-radius: var(--emsmc-corner-sm, 0.5rem);
      background: var(--emsmc-surface-neutral-elevated);
      color: var(--emsmc-text-default);
      font-weight: var(--emsmc-font-weight-bold);
    }
    .skip-link:focus {
      top: 0.5rem;
      outline: 2px solid var(--emsmc-border-focus-default);
      outline-offset: 2px;
    }
    :host {
      display: flex;
      flex-direction: column;
      min-height: 100dvh;
    }
    :host > router-outlet + * {
      flex: 1 0 auto;
    }
    .shell__logo-plate {
      display: inline-flex;
      align-items: center;
      padding: 0.25rem 0.75rem;
      border-radius: var(--emsmc-corner-sm, 0.5rem);
      background: #fff;
    }
    .shell__logo-plate--dark {
      background: #021329;
    }
    .shell__logo {
      display: block;
      height: 3.5rem;
      width: auto;
    }
    /* A phone keeps the logo beside the tabs and the profile menu, so it stays at the smaller size. */
    @media (max-width: 37.5rem) {
      .shell__logo {
        height: 2.5rem;
      }
    }
    .shell__brand-name {
      font-weight: var(--emsmc-font-weight-heavy);
      max-width: 14rem;
    }
    /* Stays at the bottom of the window, or just after the content when the page is short. */
    .shell__footer {
      position: sticky;
      bottom: 0;
      z-index: 10;
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 0.75rem;
      margin-top: auto;
      padding: 0.5rem 1.5rem;
      border-top: 1px solid var(--emsmc-border-neutral-default);
      background: var(--emsmc-surface-neutral-page);
      color: var(--emsmc-text-muted);
      font-size: var(--emsmc-font-size-small);
    }
    .shell__trailing {
      display: inline-flex;
      align-items: center;
      gap: 0.5rem;
    }
    /* The library profile has no dropdown affordance, so draw the chevron after it (decorative, the menu role comes from the trigger). */
    .shell__trailing [emsmc-profile]::after {
      content: '';
      flex: none;
      width: 20px;
      height: 20px;
      margin: 0 var(--emsmc-padding-xs, 0.25rem);
      background: var(--emsmc-icon-muted);
      mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 -960 960 960'%3E%3Cpath d='m480-348q-7 0-13-2-7-3-12-8l-190-190q-11-11-10-25 0-15 11-26 11-11 26-11 14 0 25 11l163 164 164-164q11-11 26-10 14 0 25 11 11 11 11 26 0 14-11 25l-190 189q-5 5-11 8-7 2-14 2z'/%3E%3C/svg%3E") center / contain no-repeat;
    }
    @media (forced-colors: active) {
      .shell__trailing [emsmc-profile]::after {
        forced-color-adjust: none;
        background: ButtonText;
      }
    }
  `,
})
export class ShellComponent {
  private readonly auth = inject(AuthService);
  private readonly theme = inject(EmsmcThemeService);

  protected readonly providerName = computed(() => this.auth.activeProvider()?.name ?? 'Prism');
  protected readonly providerLogo = computed(() => findProviderLogo(this.auth.activeProvider()?.name));
  protected readonly displayName = computed(() => this.auth.me()?.displayName ?? '');
  protected readonly isInternal = this.auth.isInternal;
  protected readonly themeLabel = computed(() => MODE_LABEL[this.theme.colorMode()] ?? 'System');

  protected readonly themeIcon = computed(() => MODE_ICON[this.theme.colorMode()] ?? 'brightness_auto');

  protected cycleTheme(): void {
    const next = NEXT_MODE[this.theme.colorMode()] ?? 'system';
    this.theme.setColorMode(next);
  }

  /** A hash link would reload the app because of the base href, so move focus to the page's main region directly. */
  protected skipToMain(event: Event): void {
    event.preventDefault();
    const main = document.querySelector<HTMLElement>('main');
    if (main) {
      main.tabIndex = -1;
      main.focus();
    }
  }

  protected signOut(): void {
    this.auth.logout();
  }
}
