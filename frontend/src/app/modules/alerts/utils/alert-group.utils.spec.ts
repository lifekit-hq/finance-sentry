import {type Alert} from '@shared/models/alert/alert.model';
import {describe, expect, it} from 'vitest';

import {AlertGroupUtils} from './alert-group.utils';

function makeAlert(overrides: Partial<Alert>): Alert {
  return {
    id: 'a',
    type: 'LowBalance',
    severity: 'Warning',
    title: 'Low balance on Revolut',
    message: 'Balance dropped below 200 EUR.',
    referenceId: null,
    referenceLabel: null,
    isRead: false,
    isResolved: false,
    createdAt: '2026-12-28T09:00:00Z',
    resolvedAt: null,
    occurrenceCount: 1,
    lastOccurredAt: '2026-12-28T09:00:00Z',
    ...overrides,
  };
}

// FIS-124: Alerts groups its rows into Needs you and For your information.
describe('AlertGroupUtils', () => {
  it('puts open Error and Warning alerts under Needs you', () => {
    expect(AlertGroupUtils.needsYou(makeAlert({severity: 'Error'}))).toBe(true);
    expect(AlertGroupUtils.needsYou(makeAlert({severity: 'Warning'}))).toBe(true);
  });

  it('puts an Info alert and a resolved alert under For your information', () => {
    expect(AlertGroupUtils.needsYou(makeAlert({severity: 'Info'}))).toBe(false);
    expect(AlertGroupUtils.needsYou(makeAlert({severity: 'Error', isResolved: true}))).toBe(false);
  });

  it('splits a list into the two groups and keeps each group newest first', () => {
    const rows = [
      makeAlert({id: 'sync', severity: 'Error'}),
      makeAlert({id: 'earnings', severity: 'Info'}),
      makeAlert({id: 'budget', severity: 'Warning'}),
      makeAlert({id: 'old-sync', severity: 'Error', isResolved: true}),
    ];

    const groups = AlertGroupUtils.split(rows);

    expect(groups.needsYou.map(a => a.id)).toEqual(['sync', 'budget']);
    expect(groups.information.map(a => a.id)).toEqual(['earnings', 'old-sync']);
  });
});
