import {type CmnRowSwipeAction} from '@lifekit-hq/ui';

// A swipe toward the start reveals Dismiss (Apple HIG: the destructive action on the trailing
// edge). The Dismiss X stays on the row; the swipe is a shortcut to it.
export const DISMISS_SWIPE_ACTION: CmnRowSwipeAction = {
  label: 'Dismiss',
  icon: 'X',
  tone: 'danger',
};
