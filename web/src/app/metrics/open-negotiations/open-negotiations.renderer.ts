import { MetricRenderer } from '../metric-renderer';
import { loadOpenNegotiations } from './open-negotiations.loader';
import { fromOpenNegotiations } from './open-negotiations.widget';
import { OpenNegotiationsDto } from './open-negotiations.dto';

export const OPEN_NEGOTIATIONS_RENDERER: MetricRenderer<OpenNegotiationsDto> = {
  loader: loadOpenNegotiations,
  toWidgetData: fromOpenNegotiations,
  presentations: ['tile', 'column', 'table'],
};
