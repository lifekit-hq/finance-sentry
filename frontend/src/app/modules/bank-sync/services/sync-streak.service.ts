import {Injectable} from '@angular/core';
import {ApiService} from '@lifekit-hq/core';
import {type Observable} from 'rxjs';

import {type SyncStreaksResult} from '../models/sync-streak/sync-streak.model';

@Injectable({providedIn: 'root'})
export class SyncStreakService extends ApiService {
  constructor() {
    super('sync-streaks');
  }

  public getStreaks(): Observable<SyncStreaksResult> {
    return this.get<SyncStreaksResult>('');
  }
}
