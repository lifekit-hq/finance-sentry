import {defineRouteScans} from '@lifekit-hq/tokens/screen';
import {expect, test} from '@playwright/test';

import {defineByMode} from './screen-gates';

// The design judge (impeccable) and axe-core over every wired route, at 390 and 1280, light and
// dark (docs/ROUTE-SCAN.md in lifekit-common). A route in `report` mode prints what the judge and
// axe find; one in `enforce` fails on it. An accepted finding goes in `exceptions` with its reason,
// never one that names a library component: that is fixed once in lifekit-common. One is open, for
// the library's segmented control inside a card.
const exceptions: {
  impeccable: {rule: string; routes: string[]; max?: number; reason: string}[];
} = {
  impeccable: [
    {
      rule: 'nested-cards',
      routes: ['asset-dossier'],
      reason:
        'The judge reads the library segmented control (its bordered, rounded track) in the verdict card header as a card in a card; hiding it clears the finding. Remove this once lifekit-common draws the control flat.',
    },
  ],
};

defineByMode(test, (modeTest, routes) => {
  defineRouteScans(
    {test: modeTest, expect},
    {
      routes,
      exceptions: {
        impeccable: exceptions.impeccable.filter(entry =>
          entry.routes.every(name => routes.some(route => route.name === name))
        ),
      },
    }
  );
});
