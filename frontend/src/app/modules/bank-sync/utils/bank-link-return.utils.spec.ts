import {convertToParamMap} from '@angular/router';

import {BankLinkReturnUtils} from './bank-link-return.utils';

describe('BankLinkReturnUtils.fromQuery', () => {
  it.each(['truelayer', 'enablebanking'] as const)('reads a %s link to finish', provider => {
    const params = convertToParamMap({finishConnect: provider, code: 'c-1', state: 'ref-1'});

    expect(BankLinkReturnUtils.fromQuery(params)).toEqual({
      provider,
      code: 'c-1',
      state: 'ref-1',
    });
  });

  it.each([
    [{}],
    [{finishConnect: 'enablebanking', state: 'ref-1'}],
    [{finishConnect: 'enablebanking', code: 'c-1'}],
    [{finishConnect: 'enablebanking', code: '', state: 'ref-1'}],
    [{finishConnect: 'monobank', code: 'c-1', state: 'ref-1'}],
  ])('finishes nothing for %o', query => {
    expect(BankLinkReturnUtils.fromQuery(convertToParamMap(query))).toBeNull();
  });
});

describe('BankLinkReturnUtils.fallbackErrorCode', () => {
  it.each([
    ['truelayer', 'TRUELAYER_CONNECT_FAILED'],
    ['enablebanking', 'ENABLEBANKING_CONNECT_FAILED'],
  ] as const)('names a %s failure without a code %s', (provider, code) => {
    expect(BankLinkReturnUtils.fallbackErrorCode(provider)).toBe(code);
  });
});
