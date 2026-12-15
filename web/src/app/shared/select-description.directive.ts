import { Directive, ElementRef, afterRenderEffect, inject, input } from '@angular/core';

/**
 * Ties a note on the page to an `ems-select` as its description. The select takes no description input and draws its own combobox, so the
 * reference is set on that inner `input[role="combobox"]`, where screen readers read it, and removed when there is no note.
 */
@Directive({ selector: 'ems-select[appDescribedBy]' })
export class SelectDescriptionDirective {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** The id of the element that describes the control, or null for none. */
  readonly appDescribedBy = input<string | null>(null);

  constructor() {
    afterRenderEffect(() => {
      const id = this.appDescribedBy();
      const combobox = this.host.nativeElement.querySelector('input[role="combobox"]');
      if (!combobox) return;
      if (id) {
        combobox.setAttribute('aria-describedby', id);
      } else {
        combobox.removeAttribute('aria-describedby');
      }
    });
  }
}
