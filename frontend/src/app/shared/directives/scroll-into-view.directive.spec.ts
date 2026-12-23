import {ChangeDetectionStrategy, Component, input} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {
  ASYNC_STATE_MIN_DISPLAY_MS,
  ASYNC_STATE_SHOW_DELAY_MS,
  AsyncStateComponent,
  type AsyncStateStatus,
} from '@lifekit-hq/ui';
import {type MockInstance, onTestFinished} from 'vitest';

import {ScrollIntoViewDirective} from './scroll-into-view.directive';

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'fns-host',
  imports: [ScrollIntoViewDirective],
  template: '<div [fnsScrollIntoView]="target()" data-testid="target"></div>',
})
class HostComponent {
  public readonly target = input(false);
}

// The Accounts page's shape: its institution rows exist only once the summary has loaded, inside cmn-async-state.
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'fns-loading-host',
  imports: [AsyncStateComponent, ScrollIntoViewDirective],
  template: `
    <cmn-async-state [status]="status()" emptySubMessage="Connect a bank, exchange or broker.">
      <div skeleton></div>
      @if (status() === 'success') {
        <div [fnsScrollIntoView]="true" data-testid="target"></div>
      }
    </cmn-async-state>
  `,
})
class LoadingHostComponent {
  public readonly status = input<AsyncStateStatus>('loading');
}

describe('ScrollIntoViewDirective', () => {
  const target = (host: HTMLElement) => host.querySelector('[data-testid="target"]');
  let scroll: MockInstance<Element['scrollIntoView']>;

  beforeEach(() => {
    scroll = vi.spyOn(Element.prototype, 'scrollIntoView').mockImplementation(() => undefined);
  });

  afterEach(() => vi.restoreAllMocks());

  it('scrolls the host into view on first render when asked to', () => {
    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentRef.setInput('target', true);
    fixture.detectChanges();

    expect(scroll).toHaveBeenCalledTimes(1);
    expect(scroll.mock.contexts[0]).toBe(target(fixture.nativeElement as HTMLElement));
  });

  it('leaves the page where it is otherwise', () => {
    TestBed.createComponent(HostComponent).detectChanges();

    expect(scroll).not.toHaveBeenCalled();
  });

  // The bug it guards: a `?provider=` link whose accounts loaded slower than the skeleton's show delay stayed at the top.
  it('waits while the skeleton holds the loaded content back, then scrolls to it once', () => {
    vi.useFakeTimers();
    onTestFinished(() => {
      vi.useRealTimers();
    });
    const fixture = TestBed.createComponent(LoadingHostComponent);
    const host = fixture.nativeElement as HTMLElement;
    fixture.detectChanges();
    vi.advanceTimersByTime(ASYNC_STATE_SHOW_DELAY_MS);
    fixture.detectChanges();
    fixture.componentRef.setInput('status', 'success');
    fixture.detectChanges();

    expect(target(host)).toBeNull();
    expect(scroll).not.toHaveBeenCalled();

    vi.advanceTimersByTime(ASYNC_STATE_MIN_DISPLAY_MS);
    fixture.detectChanges();
    fixture.detectChanges();

    expect(scroll).toHaveBeenCalledTimes(1);
    expect(scroll.mock.contexts[0]).toBe(target(host));
  });
});
