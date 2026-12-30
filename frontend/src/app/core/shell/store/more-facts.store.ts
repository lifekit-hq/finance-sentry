import {signalStore, withComputed, withMethods, withState} from '@ngrx/signals';

import {moreFactsComputed} from './more-facts.computed';
import {moreFactsEffects} from './more-facts.effects';
import {moreFactsMethods} from './more-facts.methods';
import {initialMoreFactsState} from './more-facts.state';

/**
 * Shell-scoped, so a return to the More page shows the last facts while it reads them again instead
 * of every row growing a line on each visit; signing out drops them with the shell.
 */
export const MoreFactsStore = signalStore(
  withState(initialMoreFactsState),
  withMethods(moreFactsMethods),
  withComputed(moreFactsComputed),
  withMethods(moreFactsEffects)
);
