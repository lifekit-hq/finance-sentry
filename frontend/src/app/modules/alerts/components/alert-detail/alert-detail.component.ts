import {ChangeDetectionStrategy, Component, computed, input, output} from '@angular/core';
import {ButtonComponent, IconComponent, RelativeTimePipe} from '@lifekit-hq/ui';
import {type Alert} from '@shared/models/alert/alert.model';
import {AlertDestinationUtils} from '@shared/utils/alert-destination.utils';
import {AlertTypeUtils} from '@shared/utils/alert-type.utils';

import {AlertMessagePipe} from '../../pipes/alert-message.pipe';
import {AlertGroupUtils} from '../../utils/alert-group.utils';
import {AlertStatusUtils} from '../../utils/alert-status.utils';

/** One alert's detail, the same body in the Alerts page's side pane, drawer and phone sheet. */
@Component({
  selector: 'fns-alert-detail',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [AlertMessagePipe, ButtonComponent, IconComponent, RelativeTimePipe],
  template: `
    <div class="flex flex-col gap-cmn-4" data-testid="alert-detail">
      <div class="flex items-start gap-cmn-3">
        <span
          [class]="
            needsYou() ? 'bg-status-warning-subtle text-status-warning' : 'bg-surface-raised'
          "
          class="flex size-9 shrink-0 items-center justify-center rounded-full"
        >
          <cmn-icon [name]="icon()" size="sm" />
        </span>
        <div class="min-w-0">
          <p class="text-cmn-base font-semibold text-text-primary" data-testid="alert-detail-title">
            {{ alert().title }}
          </p>
          <p class="text-cmn-xs text-text-secondary" data-testid="alert-detail-meta">
            {{ needsYou() ? 'Needs you' : 'For your information' }},
            {{ alert().createdAt | cmnRelativeTime: '' }}
          </p>
        </div>
      </div>

      @if (alert().message; as message) {
        <p class="text-cmn-sm text-text-primary" data-testid="alert-detail-message">
          {{ message | alertMessage }}
        </p>
      }
      @if (caption(); as caption) {
        <p class="text-cmn-xs text-text-secondary">{{ caption }}</p>
      }

      <div class="flex flex-wrap gap-cmn-3">
        @if (actionLabel(); as label) {
          <cmn-button (clicked)="acted.emit()" data-testid="alert-detail-action">{{
            label
          }}</cmn-button>
        }
        <cmn-button
          (clicked)="dismissed.emit()"
          variant="secondary"
          data-testid="alert-detail-dismiss"
          >Dismiss</cmn-button
        >
      </div>
    </div>
  `,
})
export class AlertDetailComponent {
  public readonly alert = input.required<Alert>();
  /** The alert's one action was pressed; the page opens where it goes. */
  public readonly acted = output();
  public readonly dismissed = output();

  public readonly icon = computed(() => AlertTypeUtils.meta(this.alert().type).icon);
  public readonly needsYou = computed(() => AlertGroupUtils.needsYou(this.alert()));
  public readonly actionLabel = computed(() => AlertDestinationUtils.actionLabel(this.alert()));
  public readonly caption = computed(() => AlertStatusUtils.caption(this.alert()));
}
