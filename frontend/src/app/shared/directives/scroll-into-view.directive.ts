import {Directive, ElementRef, inject, Injector, input, type OnInit} from '@angular/core';

import {DeepLinkScrollService} from '../services/deep-link-scroll.service';

/**
 * Brings the host into view once it is in the page, when `fnsScrollIntoView` is true: a deep link
 * (`?provider=`) lands on its target instead of leaving it somewhere down the page.
 */
@Directive({selector: '[fnsScrollIntoView]'})
export class ScrollIntoViewDirective implements OnInit {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly injector = inject(Injector);
  private readonly deepLinkScroll = inject(DeepLinkScrollService);

  public readonly fnsScrollIntoView = input(false);

  // ngOnInit runs inside the change detection that creates the host, with its input set, so the hook it
  // registers already runs after that same render.
  public ngOnInit(): void {
    if (this.fnsScrollIntoView()) {
      this.deepLinkScroll.scrollWhenAttached(() => this.host, this.injector);
    }
  }
}
