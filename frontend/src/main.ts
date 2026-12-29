// Registers the shared lk-* PWA elements before bootstrap so lk-install-hint captures the
// browser's one-shot `beforeinstallprompt` event.
import '@lifekit-hq/elements';

import {bootstrapApplication} from '@angular/platform-browser';

import {AppComponent} from './app/app.component';
import {appConfig} from './app/app.config';
import {
  loadErrorReporterConfig,
  provideAppErrorReporter,
} from './app/core/providers/error-reporter.provider';

// First, so appConfig's ErrorHandler (HttpErrorHandler, which reports to it) is the one in force.
async function bootstrap(): Promise<void> {
  const reporter = await loadErrorReporterConfig();
  await bootstrapApplication(AppComponent, {
    ...appConfig,
    providers: [provideAppErrorReporter(reporter), ...appConfig.providers],
  });
}

bootstrap().catch(err => console.error(err));
