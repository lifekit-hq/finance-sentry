import {TestBed} from '@angular/core/testing';

import {RowTextComponent} from './row-text.component';

function render(inputs: {facts?: (string | null)[]; warning?: string | null; dimmed?: boolean}) {
  const fixture = TestBed.createComponent(RowTextComponent);
  fixture.componentRef.setInput('name', 'Monzo');
  for (const [key, value] of Object.entries(inputs)) {
    fixture.componentRef.setInput(key, value);
  }
  fixture.detectChanges();
  return fixture.nativeElement as HTMLElement;
}

const facts = (root: HTMLElement) =>
  Array.from(root.querySelectorAll('[data-testid="row-facts"] > span:not([data-testid])')).map(s =>
    s.textContent?.trim()
  );

// FIS-116 concept, built in FIS-153: a row's name over one muted line of facts set apart by a gap,
// with a stopped connection's warning leading that line.
describe('RowTextComponent', () => {
  it('shows the facts in order and leaves out the missing ones', () => {
    const root = render({facts: ['Monzo', null, 'Groceries', '', 'Pending']});
    expect(root.querySelector('[data-testid="row-name"]')?.textContent).toBe('Monzo');
    expect(facts(root)).toEqual(['Monzo', 'Groceries', 'Pending']);
    expect(root.querySelector('[data-testid="row-facts"]')?.textContent).not.toContain('·');
  });

  it('draws no fact line when there is nothing to say', () => {
    expect(render({facts: [null]}).querySelector('[data-testid="row-facts"]')).toBeNull();
  });

  it('leads the fact line with a warning', () => {
    const root = render({facts: ['2 accounts'], warning: 'Stopped 2d ago'});
    const line = root.querySelector('[data-testid="row-facts"]');
    expect(line?.firstElementChild?.getAttribute('data-testid')).toBe('row-warning');
    expect(line?.textContent?.replace(/\s+/g, ' ').trim()).toBe('Stopped 2d ago 2 accounts');
  });

  it('mutes the name of a dimmed row', () => {
    const name = render({dimmed: true}).querySelector('[data-testid="row-name"]');
    expect(name?.className).toContain('text-text-secondary');
  });
});
