import {computed, type Signal} from '@angular/core';

interface StateSignals {
  unreadCount: Signal<number>;
}

export function topAlertComputed(store: StateSignals) {
  return {
    /** Unread alerts that need the owner beyond the one shown; the server lists those first. */
    moreCount: computed(() => Math.max(0, store.unreadCount() - 1)),
  };
}
