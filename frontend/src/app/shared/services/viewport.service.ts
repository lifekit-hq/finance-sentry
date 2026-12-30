import {BreakpointObserver} from '@angular/cdk/layout';
import {inject, Injectable} from '@angular/core';
import {toSignal} from '@angular/core/rxjs-interop';
import {CMN_MEDIA_XL} from '@lifekit-hq/ui';
import {map} from 'rxjs';

/** Whether the window is wide enough for the page's side column, at the same breakpoint the kit's page lays it out. */
@Injectable({providedIn: 'root'})
export class ViewportService {
  private readonly breakpoints = inject(BreakpointObserver);

  public readonly wide = toSignal(
    this.breakpoints.observe(CMN_MEDIA_XL).pipe(map(state => state.matches)),
    {initialValue: this.breakpoints.isMatched(CMN_MEDIA_XL)}
  );
}
