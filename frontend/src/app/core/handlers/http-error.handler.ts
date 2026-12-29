import {HttpErrorResponse} from '@angular/common/http';
import {type ErrorHandler, inject, Injectable, InjectionToken} from '@angular/core';
import {ErrorMessageService} from '@lifekit-hq/core';
import {type Nullable, ToastService} from '@lifekit-hq/ui';
import {captureException} from '@sentry/angular';

const UNAUTHORIZED_STATUS = 401;
const GENERIC_ERROR = 'An unexpected error occurred.';

interface ApiErrorBody {
  errorCode?: string;
  message?: string;
}

/** The SDK's capture call, injectable so a spec can observe it: the SDK's module exports cannot be spied on reliably. */
export const CAPTURE_EXCEPTION = new InjectionToken<typeof captureException>('CAPTURE_EXCEPTION', {
  providedIn: 'root',
  factory: () => captureException,
});

@Injectable()
export class HttpErrorHandler implements ErrorHandler {
  private readonly toastService = inject(ToastService);
  private readonly errorMessages = inject(ErrorMessageService);
  private readonly capture = inject(CAPTURE_EXCEPTION);

  public handleError(error: unknown): void {
    if (error instanceof HttpErrorResponse) {
      if (error.status === UNAUTHORIZED_STATUS) {
        return;
      }
      const body = error.error as Nullable<ApiErrorBody>;
      const message = this.errorMessages.resolve(body?.errorCode) ?? body?.message ?? GENERIC_ERROR;
      this.toastService.error(message);
    } else {
      // A failed HTTP call is the api's to report; only a fault in the page itself is reported here. A no-op
      // until the shared reporter has started the SDK.
      this.capture(error);
    }
    console.error(error);
  }
}
