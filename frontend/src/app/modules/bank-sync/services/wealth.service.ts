import {Injectable} from '@angular/core';
import {ApiService} from '@lifekit-hq/core';
import {type Observable} from 'rxjs';

import {type WealthSummaryResponse} from '../../../shared/models/wealth/wealth.model';
import {type CashflowProfile} from '../models/cashflow-profile/cashflow-profile.model';
import {type FireProjection} from '../models/fire/fire.model';
import {type GoalsProgress} from '../models/goals-progress/goals-progress.model';
import {type MonthlyIncomeLens} from '../models/income-lens/income-lens.model';
import {type NetWorthProjection} from '../models/projection/projection.model';

@Injectable({providedIn: 'root'})
export class WealthService extends ApiService {
  constructor() {
    super('wealth');
  }

  public getSummary(): Observable<WealthSummaryResponse> {
    return this.get<WealthSummaryResponse>('summary');
  }

  public getFireProjection(): Observable<FireProjection> {
    return this.get<FireProjection>('fire');
  }

  public getNetWorthProjection(): Observable<NetWorthProjection> {
    return this.get<NetWorthProjection>('projection');
  }

  public getMonthlyIncomeLens(): Observable<MonthlyIncomeLens> {
    return this.get<MonthlyIncomeLens>('income-lens');
  }

  public getCashflowProfile(): Observable<CashflowProfile> {
    return this.get<CashflowProfile>('cashflow-profile');
  }

  public getGoalsProgress(): Observable<GoalsProgress> {
    return this.get<GoalsProgress>('goals');
  }
}
