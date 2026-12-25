/** A bank whose consent page sends the person back to Accounts, where the signed-in app finishes the link. */
export type BankLinkProvider = 'truelayer' | 'enablebanking';

/** The bank's one-time code and the pending connection's reference, as the bank's callback handed them back. */
export interface FinalizeBankLinkRequest {
  readonly code: string;
  readonly state: string;
}

export interface FinalizeBankLinkResponse {
  readonly accountsConnected: number;
}

/** A bank link waiting to be finished, read from the Accounts address the callback redirected to. */
export interface BankLinkReturn extends FinalizeBankLinkRequest {
  readonly provider: BankLinkProvider;
}
