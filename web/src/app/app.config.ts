import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter } from '@angular/router';
import { provideEmsmcIcons, provideEmsmcUi } from '@ems-management-consultants/ui/setup';
import { authInterceptor } from './auth/auth.interceptor';
import { APP_ICONS } from './icons';
import { freshnessInterceptor } from './shared/data-freshness.service';
import { ScrollRestoreService } from './shared/scroll-restore.service';
import { routes } from './app.routes';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideEmsmcUi(),
    provideEmsmcIcons(APP_ICONS),
    provideHttpClient(withInterceptors([authInterceptor, freshnessInterceptor])),
    provideRouter(routes),
    // Back returns to where the page was scrolled once its figures have loaded; a new page opens at the top.
    provideAppInitializer(() => void inject(ScrollRestoreService)),
  ],
};
