import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * A grey block that stands where a figure or chart will be while it loads, so the page keeps its shape and does not look stopped.
 * It is decoration: the screen reader is told by the `role="status"` text of the container that is loading, never by the blocks.
 */
@Component({
  selector: 'app-skeleton',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    class: 'emsmc-skeleton',
    'aria-hidden': 'true',
    '[style.--emsmc-skeleton-width]': 'width()',
    '[style.--emsmc-skeleton-height]': 'height()',
    '[style.--emsmc-skeleton-radius]': 'radius()',
  },
  template: '',
  styles: `
    :host {
      max-width: 100%;
    }
    @media (forced-colors: active) {
      :host {
        border: 1px solid GrayText;
      }
    }
  `,
})
export class SkeletonComponent {
  readonly width = input('100%');
  readonly height = input('1rem');
  readonly radius = input('0.375rem');
}
