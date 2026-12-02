import { EnvironmentProviders, Provider } from '@angular/core';
import { provideEmsmcIcons } from '@ems-management-consultants/ui/setup';
import { APP_ICONS } from './app/icons';

/** Every spec draws the app's icons as the app does. */
const providers: (Provider | EnvironmentProviders)[] = [provideEmsmcIcons(APP_ICONS)];

export default providers;
