import {BreakpointObserver} from '@angular/cdk/layout';
import {computed, inject, Injectable} from '@angular/core';
import {toSignal} from '@angular/core/rxjs-interop';
import {CMN_MEDIA_XL, CmnShellService} from '@lifekit-hq/ui';
import {map} from 'rxjs';

/** What the window allows, at the breakpoints the kit's page and shell lay themselves out by. */
@Injectable({providedIn: 'root'})
export class ViewportService {
  private readonly breakpoints = inject(BreakpointObserver);
  private readonly shell = inject(CmnShellService);

  /** Wide enough for the page's side column. */
  public readonly wide = toSignal(
    this.breakpoints.observe(CMN_MEDIA_XL).pipe(map(state => state.matches)),
    {initialValue: this.breakpoints.isMatched(CMN_MEDIA_XL)}
  );

  /**
   * The kit's phone shell: a narrow window, or a phone held sideways. There a page's title stands
   * alone, without the line of description under it a wider window has room for.
   */
  public readonly phone = this.shell.isPhone;

  /**
   * Whether a list page holds its title, lead and filters in place and scrolls only its rows
   * (`cmn-page fill` around a `cmn-page-scroll`), which keeps the filters beside a long list on a
   * tablet or a PC. In the phone shell, the pinned blocks left the rows a third of the screen, so
   * there the whole page scrolls as one: the large title shrinks into the top bar and the filters
   * scroll away, the iOS large-title list the agreed concept draws.
   */
  public readonly listScrollsInside = computed(() => !this.phone());
}
