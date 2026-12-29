import {HttpErrorResponse} from '@angular/common/http';
import {TestBed} from '@angular/core/testing';
import {ErrorMessageService} from '@lifekit-hq/core';
import {ToastService} from '@lifekit-hq/ui';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import {CAPTURE_EXCEPTION, HttpErrorHandler} from './http-error.handler';

// A fault in the page is reported to the error tracker; a failed HTTP call is the api's to report.
describe('HttpErrorHandler', () => {
  const toast = {error: vi.fn()};
  const captureException = vi.fn();
  let handler: HttpErrorHandler;

  beforeEach(() => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
    TestBed.configureTestingModule({
      providers: [
        HttpErrorHandler,
        {provide: ToastService, useValue: toast},
        {provide: CAPTURE_EXCEPTION, useValue: captureException},
        {provide: ErrorMessageService, useValue: {resolve: () => undefined}},
      ],
    });
    handler = TestBed.inject(HttpErrorHandler);
  });

  afterEach(() => {
    vi.clearAllMocks();
    vi.restoreAllMocks();
  });

  it('reports a thrown TypeError to the tracker', () => {
    const fault = new TypeError("Cannot read properties of undefined (reading 'balance')");

    handler.handleError(fault);

    expect(captureException).toHaveBeenCalledWith(fault);
  });

  it('does not report a failed HTTP call, which only shows a toast', () => {
    handler.handleError(new HttpErrorResponse({status: 500, error: {message: 'Sync failed'}}));

    expect(captureException).not.toHaveBeenCalled();
    expect(toast.error).toHaveBeenCalledWith('Sync failed');
  });
});
