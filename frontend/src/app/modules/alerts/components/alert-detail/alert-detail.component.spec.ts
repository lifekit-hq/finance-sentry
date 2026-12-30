import {TestBed} from '@angular/core/testing';
import {provideRouter} from '@angular/router';
import {type Alert} from '@shared/models/alert/alert.model';
import {describe, expect, it} from 'vitest';

import {AlertDetailComponent} from './alert-detail.component';

const ALERT: Alert = {
  id: 'a1',
  type: 'BudgetBreach',
  severity: 'Warning',
  title: 'Groceries budget exceeded',
  message: 'You have spent 412 EUR of your 400 EUR budget.',
  referenceId: null,
  referenceLabel: null,
  isRead: false,
  isResolved: false,
  createdAt: '2026-12-28T09:00:00Z',
  resolvedAt: null,
  occurrenceCount: 1,
  lastOccurredAt: '2026-12-28T09:00:00Z',
};

function render(item: Alert) {
  TestBed.configureTestingModule({providers: [provideRouter([])]});
  const fixture = TestBed.createComponent(AlertDetailComponent);
  fixture.componentRef.setInput('alert', item);
  fixture.detectChanges();
  return {fixture, el: fixture.nativeElement as HTMLElement};
}

function text(el: HTMLElement, id: string): string | undefined {
  return el.querySelector(`[data-testid="${id}"]`)?.textContent?.trim();
}

// FIS-124: the detail holds the alert's whole text, its one action and Dismiss.
describe('AlertDetailComponent', () => {
  it('shows the title, the group, the whole message, one action and Dismiss', () => {
    const {el} = render(ALERT);

    expect(text(el, 'alert-detail-title')).toBe('Groceries budget exceeded');
    expect(text(el, 'alert-detail-meta')).toContain('Needs you');
    expect(text(el, 'alert-detail-message')).toContain('You have spent');
    expect(text(el, 'alert-detail-action')).toBe('Open budgets');
    expect(text(el, 'alert-detail-dismiss')).toBe('Dismiss');
  });

  it('says For your information for an informational alert', () => {
    const {el} = render({...ALERT, severity: 'Info'});

    expect(text(el, 'alert-detail-meta')).toContain('For your information');
  });

  it('offers only Dismiss for an alert that opens nowhere', () => {
    const {el} = render({...ALERT, type: 'JobFailure'});

    expect(el.querySelector('[data-testid="alert-detail-action"]')).toBeNull();
    expect(text(el, 'alert-detail-dismiss')).toBe('Dismiss');
  });

  it('emits when the action or Dismiss is pressed', () => {
    const {fixture, el} = render(ALERT);
    const emitted: string[] = [];
    fixture.componentInstance.acted.subscribe(() => emitted.push('acted'));
    fixture.componentInstance.dismissed.subscribe(() => emitted.push('dismissed'));

    (el.querySelector('[data-testid="alert-detail-action"] button') as HTMLButtonElement).click();
    (el.querySelector('[data-testid="alert-detail-dismiss"] button') as HTMLButtonElement).click();

    expect(emitted).toEqual(['acted', 'dismissed']);
  });
});
