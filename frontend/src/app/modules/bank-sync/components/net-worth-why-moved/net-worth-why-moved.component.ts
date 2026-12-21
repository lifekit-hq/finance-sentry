import {ChangeDetectionStrategy, Component, computed, inject, input} from '@angular/core';
import {type Params, RouterLink} from '@angular/router';
import {
  AsyncStateComponent,
  CardComponent,
  IconComponent,
  type Nullable,
  SkeletonComponent,
} from '@lifekit-hq/ui';

import {AppRoute} from '../../../../shared/enums/app-route/app-route.enum';
import {MoneyPipe} from '../../../../shared/pipes/money.pipe';
import {
  NET_WORTH_BRIDGE_ESTIMATE_NOTE,
  NET_WORTH_BRIDGE_SUMMARY_ICONS,
  NET_WORTH_BRIDGE_SUMMARY_LABELS,
} from '../../constants/net-worth-bridge/net-worth-bridge.constants';
import {NetWorthBridgeStore} from '../../store/net-worth-bridge/net-worth-bridge.store';
import {NetWorthBridgeUtils} from '../../utils/net-worth-bridge.utils';

const SKELETON_LINES = 3;

/**
 * Home's "why it moved": the net worth bridge over the page's window read as two lines - what you
 * saved and what markets did - each as an icon, a label and a value with one muted sentence under it,
 * and the page's net worth change. The full statement,
 * with the currency effect, revaluation, linked accounts and the unexplained residual, is on Breakdown.
 */
@Component({
  selector: 'fns-net-worth-why-moved',
  imports: [
    AsyncStateComponent,
    CardComponent,
    IconComponent,
    MoneyPipe,
    RouterLink,
    SkeletonComponent,
  ],
  templateUrl: './net-worth-why-moved.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [NetWorthBridgeStore],
})
export class NetWorthWhyMovedComponent {
  public readonly store = inject(NetWorthBridgeStore);
  /** The window in words, after the title ("Last 3 months"). */
  public readonly period = input.required<string>();
  /** The page's net worth change over the window; null while it has none to state. */
  public readonly change = input.required<Nullable<number>>();
  /** Breakdown's query for the same window, behind the details link. */
  public readonly detailsParams = input<Params>({});
  public readonly breakdownRoute = AppRoute.FlowBreakdown;
  public readonly icons = NET_WORTH_BRIDGE_SUMMARY_ICONS;
  public readonly changeLabel = NET_WORTH_BRIDGE_SUMMARY_LABELS.change;
  public readonly estimateNote = NET_WORTH_BRIDGE_ESTIMATE_NOTE;
  public readonly skeletonLines = Array.from({length: SKELETON_LINES});
  public readonly summary = computed(() => {
    const bridge = this.store.bridge();
    return bridge ? NetWorthBridgeUtils.summary(bridge, this.change()) : null;
  });
}
