import {computed, type Signal} from '@angular/core';

import {MoreFactUtils} from '../utils/more-fact.utils';
import {type MoreFactsState} from './more-facts.state';

export function moreFactsComputed(store: {reads: Signal<MoreFactsState['reads']>}) {
  return {
    byRoute: computed(() => MoreFactUtils.byRoute(store.reads())),
  };
}
