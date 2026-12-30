import {DatePipe} from '@angular/common';
import {ChangeDetectionStrategy, Component, input, output} from '@angular/core';
import {ButtonComponent, type Nullable, TagComponent} from '@lifekit-hq/ui';

import {
  type RecommendationDto,
  type RecommendationVerdict,
} from '../../../../shared/models/recommendation/recommendation.model';
import {type ScorecardDto} from '../../../../shared/models/scorecard/scorecard.model';
import {
  RECOMMENDATION_STATUS_LABEL,
  RECOMMENDATION_STATUS_VARIANT,
} from '../../constants/recommendation/recommendation.constants';
import {RecommendationExcessPipe, RecommendationOutcomePipe} from '../../pipes/recommendation.pipe';
import {RecommendationCardComponent} from '../recommendation-card/recommendation-card.component';

/**
 * One proposal opened from the Decisions queue, in the pane or the sheet: the whole record (why, invalidation,
 * evidence, verdict) and, while it waits, Reject and Confirm held at the foot so the decision is never below
 * the fold; once decided, what was recorded.
 */
@Component({
  selector: 'fns-decision-detail',
  imports: [
    ButtonComponent,
    DatePipe,
    RecommendationCardComponent,
    RecommendationExcessPipe,
    RecommendationOutcomePipe,
    TagComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'block'},
  template: `
    @let rec = recommendation();
    <div class="flex flex-col gap-cmn-4" data-testid="decision-detail">
      <fns-recommendation-card
        [recommendation]="rec"
        [scorecard]="scorecard()"
        [showActions]="false"
        [framed]="false"
        [linkTicker]="true"
      />

      @if (rec.status === 'Pending') {
        <div
          class="sticky bottom-0 flex gap-cmn-2 border-t border-border-default bg-surface-card py-cmn-3"
          data-testid="decision-actions"
        >
          <cmn-button
            (clicked)="decide.emit('reject')"
            variant="secondary"
            class="flex-1"
            data-testid="recommendation-reject"
          >
            Reject
          </cmn-button>
          <cmn-button
            (clicked)="decide.emit('confirm')"
            class="flex-1"
            data-testid="recommendation-confirm"
          >
            Confirm…
          </cmn-button>
        </div>
      } @else {
        <div
          class="flex flex-col gap-cmn-1 border-t border-border-default pt-cmn-3 text-cmn-sm text-text-secondary"
          data-testid="decision-recorded"
        >
          <p>
            <cmn-tag [variant]="statusVariant[rec.status]">{{ statusLabel[rec.status] }}</cmn-tag>
            {{ rec.decidedAt ?? rec.expiresAt | date: 'mediumDate' }}
          </p>
          <p class="break-words">{{ rec | recommendationOutcome }}</p>
          @if (rec | recommendationExcess; as excess) {
            <p class="tabular-nums">{{ excess }}</p>
          }
        </div>
      }
    </div>
  `,
})
export class DecisionDetailComponent {
  public readonly recommendation = input.required<RecommendationDto>();
  /** The ticker's scorecard; absent while it loads or when it could not be read. */
  public readonly scorecard = input<Nullable<ScorecardDto>>(null);
  public readonly decide = output<RecommendationVerdict>();

  public readonly statusLabel = RECOMMENDATION_STATUS_LABEL;
  public readonly statusVariant = RECOMMENDATION_STATUS_VARIANT;
}
