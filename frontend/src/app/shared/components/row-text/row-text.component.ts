import {ChangeDetectionStrategy, Component, computed, input} from '@angular/core';
import {IconComponent, type Nullable} from '@lifekit-hq/ui';

/**
 * A row's name and its one muted fact line, for a list row's `body` slot: facts stand apart by a gap,
 * never a dot. A warning leads the line in the warning colour with its icon (a stopped connection).
 */
@Component({
  selector: 'fns-row-text',
  imports: [IconComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'block min-w-0'},
  template: `
    <div [class]="nameClasses()" data-testid="row-name">{{ name() }}</div>
    @if (warning() || shownFacts().length > 0) {
      <div
        class="flex min-w-0 items-center gap-x-cmn-3 overflow-hidden whitespace-nowrap text-cmn-xs text-text-secondary"
        data-testid="row-facts"
      >
        @if (warning(); as warning) {
          <span
            class="flex shrink-0 items-center gap-cmn-1 text-status-warning"
            data-testid="row-warning"
          >
            <cmn-icon name="TriangleAlert" size="sm" aria-hidden="true" />{{ warning }}
          </span>
        }
        @for (fact of shownFacts(); track $index) {
          <span class="truncate">{{ fact }}</span>
        }
      </div>
    }
  `,
})
export class RowTextComponent {
  public readonly name = input.required<string>();
  /** The facts in reading order; an empty or missing one is left out. */
  public readonly facts = input<Nullable<string>[]>([]);
  public readonly warning = input<Nullable<string>>(null);
  /** A pending row reads muted, as the list row's own label does. */
  public readonly dimmed = input(false);

  public readonly shownFacts = computed(() =>
    this.facts().filter((fact): fact is string => !!fact)
  );
  public readonly nameClasses = computed(
    () =>
      `truncate font-label text-cmn-sm font-medium ${this.dimmed() ? 'text-text-secondary' : 'text-text-primary'}`
  );
}
