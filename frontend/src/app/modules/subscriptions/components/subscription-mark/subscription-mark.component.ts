import {SlicePipe, UpperCasePipe} from '@angular/common';
import {ChangeDetectionStrategy, Component, input} from '@angular/core';
import {IconComponent, InstitutionAvatarComponent} from '@lifekit-hq/ui';

import {type Subscription} from '../../models/subscription/subscription.model';
import {CategoryIconPipe} from '../../pipes/category-icon.pipe';
import {MerchantColorPipe} from '../../pipes/merchant-color.pipe';
import {MerchantIconUrlPipe} from '../../pipes/merchant-icon-url.pipe';

/**
 * A subscription's 36px mark, on its row and in its detail: the curated merchant's icon (served by our
 * API; the shared avatar falls back to the initial if it fails to load), else the row's category icon,
 * else the initial, on the merchant's fixed colour.
 */
@Component({
  selector: 'fns-subscription-mark',
  imports: [
    CategoryIconPipe,
    IconComponent,
    InstitutionAvatarComponent,
    MerchantColorPipe,
    MerchantIconUrlPipe,
    SlicePipe,
    UpperCasePipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'flex size-9 shrink-0'},
  template: `
    @if (row().iconId | merchantIconUrl; as iconUrl) {
      <div class="flex size-9 items-center justify-center" data-testid="merchant-icon">
        <cmn-institution-avatar [logoUrl]="iconUrl" [name]="row().merchantName || '?'" size="lg" />
      </div>
    } @else {
      <div
        [style.background]="row().merchantName | merchantColor"
        class="flex size-9 items-center justify-center rounded-cmn-md font-bold text-text-inverse"
      >
        @if (row().category | categoryIcon; as fallbackIcon) {
          <cmn-icon [name]="fallbackIcon" data-testid="category-icon" size="sm" />
        } @else {
          {{ row().merchantName || '?' | slice: 0 : 1 | uppercase }}
        }
      </div>
    }
  `,
})
export class SubscriptionMarkComponent {
  public readonly row =
    input.required<Pick<Subscription, 'iconId' | 'merchantName' | 'category'>>();
}
