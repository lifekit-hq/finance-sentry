import {afterEveryRender, Injectable, type Injector} from '@angular/core';
import {type Nullable} from '@lifekit-hq/ui';

/**
 * Lands a deep link (`?provider=`, an alert's `#fragment`) on its target. A target inside cmn-async-state can
 * render before it is in the page: once loading outlasts the skeleton's show delay, the loaded content stays out
 * of the document until the skeleton's minimum display ends. A scroll at the first render after the target is
 * created lands on nothing then, so this one waits for the first render that finds the target in the page.
 */
@Injectable({providedIn: 'root'})
export class DeepLinkScrollService {
  /** Scrolls the target to the top of the page at the first render it is in the page, then stops. */
  public scrollWhenAttached(find: () => Nullable<Element>, injector: Injector): void {
    const landing = afterEveryRender(
      () => {
        const target = find();
        if (target?.isConnected) {
          landing.destroy();
          target.scrollIntoView({block: 'start'});
        }
      },
      {injector}
    );
  }
}
