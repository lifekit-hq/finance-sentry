import {type CmnRowSwipeAction} from '@lifekit-hq/ui';

// A swipe toward the start reveals Dismiss (Apple HIG: the destructive action on the trailing
// edge). The row has no Dismiss button of its own, so the tray is also the keyboard route to it.
export const DISMISS_SWIPE_ACTION: CmnRowSwipeAction = {
  label: 'Dismiss',
  icon: 'X',
  tone: 'danger',
};
