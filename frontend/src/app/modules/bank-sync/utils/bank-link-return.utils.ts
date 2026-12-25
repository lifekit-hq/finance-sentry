import {type ParamMap} from '@angular/router';
import {type Nullable} from '@lifekit-hq/ui';

import {BANK_LINK_PROVIDERS} from '../constants/bank-link/bank-link.constants';
import {type BankLinkProvider, type BankLinkReturn} from '../models/bank-link/bank-link.model';

export class BankLinkReturnUtils {
  /** The link to finish, or null unless the address names a known bank with both its code and state. */
  public static fromQuery(params: ParamMap): Nullable<BankLinkReturn> {
    const provider = BANK_LINK_PROVIDERS.find(
      candidate => candidate === params.get('finishConnect')
    );
    const code = params.get('code');
    const state = params.get('state');
    if (!provider || !code || !state) {
      return null;
    }
    return {provider, code, state};
  }

  /** What the failure toast names when the API answered without an error code (offline, a gateway page). */
  public static fallbackErrorCode(provider: BankLinkProvider): string {
    return `${provider.toUpperCase()}_CONNECT_FAILED`;
  }
}
