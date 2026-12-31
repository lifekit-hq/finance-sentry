import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import {
  AsyncStateComponent,
  CardComponent,
  InstitutionAvatarComponent,
  ListItemRowComponent,
  ListSectionComponent,
  PageComponent,
  PageScrollComponent,
  ProseComponent,
  SkeletonComponent,
} from '@lifekit-hq/ui';

import {RowTextComponent} from '../../../../shared/components/row-text/row-text.component';
import {
  GAIN_TEXT_CLASS,
  LOSS_TEXT_CLASS,
} from '../../../../shared/constants/chart-colour/chart-colour.constants';
import {type RecommendationDto} from '../../../../shared/models/recommendation/recommendation.model';
import {ViewportService} from '../../../../shared/services/viewport.service';
import {AsyncViewUtils} from '../../../../shared/utils/async-view.utils';
import {DecisionDetailComponent} from '../../components/decision-detail/decision-detail.component';
import {ThesisRevisionsSectionComponent} from '../../components/thesis-revisions-section/thesis-revisions-section.component';
import {
  DECISION_SKELETON_DECIDED_ROWS,
  DECISION_SKELETON_PENDING_ROWS,
  DECISIONS_EMPTY_COPY,
  RECOMMENDATION_ACTION_LABEL,
} from '../../constants/recommendation/recommendation.constants';
import {
  RecommendationExcessBasisPipe,
  RecommendationExcessFigurePipe,
  RecommendationExcessTonePipe,
  RecommendationFactsPipe,
  RecommendationRowValuePipe,
} from '../../pipes/recommendation.pipe';
import {DecisionsStore} from '../../store/decisions/decisions.store';
import {type OutcomeTone} from '../../utils/recommendation.utils';

/**
 * The Decisions queue on the Ledger tab: pending proposals oldest first, then the last 30 days' outcomes. A row
 * opens its proposal beside the list from 1280px and in a bottom sheet below, where Reject and Confirm wait.
 */
@Component({
  selector: 'fns-decisions',
  imports: [
    AsyncStateComponent,
    CardComponent,
    DecisionDetailComponent,
    InstitutionAvatarComponent,
    ListItemRowComponent,
    ListSectionComponent,
    PageComponent,
    PageScrollComponent,
    ProseComponent,
    RecommendationExcessBasisPipe,
    RecommendationExcessFigurePipe,
    RecommendationExcessTonePipe,
    RecommendationFactsPipe,
    RecommendationRowValuePipe,
    RowTextComponent,
    SkeletonComponent,
    ThesisRevisionsSectionComponent,
  ],
  providers: [DecisionsStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'flex min-h-0 flex-1 flex-col'},
  templateUrl: './decisions.component.html',
})
export class DecisionsComponent {
  /** A link that names a proposal opens it once the queue has loaded it. */
  private awaitingLink: boolean;

  public readonly store = inject(DecisionsStore);
  public readonly viewport = inject(ViewportService);

  public readonly emptyCopy = DECISIONS_EMPTY_COPY;
  public readonly skeletonSections = [
    DECISION_SKELETON_PENDING_ROWS,
    DECISION_SKELETON_DECIDED_ROWS,
  ];
  public readonly actionLabel = RECOMMENDATION_ACTION_LABEL;
  public readonly toneClass: Readonly<Record<OutcomeTone, string>> = {
    gain: GAIN_TEXT_CLASS,
    loss: LOSS_TEXT_CLASS,
  };
  public readonly detailOpen = signal(false);
  public readonly kind = computed(() =>
    AsyncViewUtils.splitKind(
      this.store.view().status === 'loading',
      this.store.pending().length + this.store.decided().length
    )
  );

  constructor() {
    this.awaitingLink = this.store.selectedId() !== null;
    effect(() => {
      const chosen = this.store.selected();
      untracked(() => {
        if (chosen && this.awaitingLink) {
          this.awaitingLink = false;
          this.detailOpen.set(true);
        } else if (!chosen && this.detailOpen()) {
          this.detailOpen.set(false);
        }
      });
    });
  }

  public select(rec: RecommendationDto): void {
    this.store.choose(rec);
    this.detailOpen.set(true);
  }

  /** ArrowDown and ArrowUp in the list move the selection one row, from the pending rows into the decided. */
  public step(direction: 1 | -1): void {
    const rows = [...this.store.pending(), ...this.store.decided()];
    const current = rows.findIndex(rec => rec.id === this.store.selectedId());
    const next = rows[Math.min(Math.max(current + direction, 0), rows.length - 1)];
    if (next) {
      this.select(next);
    }
  }
}
