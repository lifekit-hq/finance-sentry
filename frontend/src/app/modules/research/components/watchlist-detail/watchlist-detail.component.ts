import {ChangeDetectionStrategy, Component, input, output} from '@angular/core';
import {RouterLink} from '@angular/router';
import {ButtonComponent, InstitutionAvatarComponent} from '@lifekit-hq/ui';

import {type WatchlistRow} from '../../models/watchlist/watchlist.model';

/**
 * One watched name, the same body in the pane beside the list from 1280px and in the sheet below it:
 * its mark, ticker and facts, the note in full (the trigger that would make the owner act), the way
 * to its dossier, and Remove.
 */
@Component({
  selector: 'fns-watchlist-detail',
  imports: [ButtonComponent, InstitutionAvatarComponent, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'block'},
  template: `
    <div class="flex flex-col gap-cmn-6" data-testid="watchlist-detail">
      <div class="flex items-center gap-cmn-3">
        <cmn-institution-avatar [name]="row().ticker" size="lg" />
        <div class="min-w-0 flex-1">
          <h2
            class="truncate font-headline text-cmn-lg font-semibold text-text-primary"
            data-testid="watchlist-detail-ticker"
          >
            {{ row().ticker }}
          </h2>
          <p
            class="flex flex-wrap gap-x-cmn-3 text-cmn-sm text-text-secondary"
            data-testid="watchlist-detail-facts"
          >
            @for (fact of facts(); track $index) {
              <span>{{ fact }}</span>
            }
          </p>
        </div>
      </div>

      @if (row().note; as note) {
        <p
          class="whitespace-pre-line break-words text-cmn-sm text-text-primary"
          data-testid="watchlist-row-note"
        >
          {{ note }}
        </p>
      }

      <div class="flex flex-wrap items-center gap-cmn-4">
        <a
          [routerLink]="row().dossierRoute"
          class="text-cmn-sm font-medium text-accent-default hover:underline"
          data-testid="watchlist-ticker-link"
          >Open {{ row().ticker }}</a
        >
        <cmn-button
          [disabled]="!removable()"
          (clicked)="remove.emit()"
          variant="danger-tertiary"
          icon="Trash2"
          data-testid="watchlist-remove"
          >Remove {{ row().ticker }}</cmn-button
        >
      </div>
    </div>
  `,
})
export class WatchlistDetailComponent {
  public readonly row = input.required<WatchlistRow>();
  /** The row's fact line, the same as its row says. */
  public readonly facts = input<string[]>([]);
  /** False while the name is still being added, or the list reloads. */
  public readonly removable = input(true);
  public readonly remove = output();
}
