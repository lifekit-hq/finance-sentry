import {type BankLinkProvider} from '../../models/bank-link/bank-link.model';

/** The query keys the bank callback puts on `/accounts/list`; the page drops them once read. */
export const BANK_LINK_RETURN_KEYS = ['finishConnect', 'code', 'state'] as const;

export const BANK_LINK_PROVIDERS: readonly BankLinkProvider[] = ['truelayer', 'enablebanking'];
