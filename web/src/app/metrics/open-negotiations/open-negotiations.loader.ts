import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { MetricQuery, metricsBase } from '../shared/metric-http';
import { OpenNegotiationsDto } from './open-negotiations.dto';

/** GET .../open-negotiations for the Service Line and, when given, the Reporting Division. It has no period: the figures are what is open now. */
export function fetchOpenNegotiations(http: HttpClient, providerId: string, serviceLine: MetricQuery['serviceLine'], division?: string): Observable<OpenNegotiationsDto> {
  const params = new HttpParams().set('serviceLine', serviceLine);
  return http.get<OpenNegotiationsDto>(`${metricsBase(providerId)}/open-negotiations`, { params: division ? params.set('division', division) : params });
}

/** The widget loader: the page's period is not sent. */
export function loadOpenNegotiations(http: HttpClient, q: MetricQuery): Observable<OpenNegotiationsDto> {
  return fetchOpenNegotiations(http, q.providerId, q.serviceLine, q.division);
}
