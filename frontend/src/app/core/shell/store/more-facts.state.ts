import {type MoreFactsReads} from '../models/more-facts.model';

export interface MoreFactsState {
  reads: MoreFactsReads;
}

export const initialMoreFactsState: MoreFactsState = {
  reads: {estimates: null, subscriptions: null, watchlistCount: null, toReviewCount: null},
};
