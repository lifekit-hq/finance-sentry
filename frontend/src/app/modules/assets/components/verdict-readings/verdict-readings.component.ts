import {ChangeDetectionStrategy, Component, computed, input} from '@angular/core';

import {type ScorecardDto} from '../../../../shared/models/scorecard/scorecard.model';
import {ScorecardUtils} from '../../../../shared/utils/scorecard.utils';
import {
  READING_TONE_CLASS,
  READINGS_HEADING,
} from '../../constants/dossier/dossier-verdict.constants';

/**
 * The readings the verdict word comes from, side by side (rules v3): Business, the price tag and the timing note. They
 * are shown as the backend read them and never added into one score; the timing note says it decides no word. A fund has
 * only its timing note, since it is read through its holdings.
 */
@Component({
  selector: 'fns-verdict-readings',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {class: 'block'},
  templateUrl: './verdict-readings.component.html',
})
export class VerdictReadingsComponent {
  public readonly scorecard = input.required<ScorecardDto>();

  public readonly heading = READINGS_HEADING;
  public readonly toneClass = READING_TONE_CLASS;

  public readonly readings = computed(() => ScorecardUtils.readings(this.scorecard()));
}
