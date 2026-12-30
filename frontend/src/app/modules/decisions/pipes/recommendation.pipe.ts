import {Pipe, type PipeTransform} from '@angular/core';
import {type Nullable} from '@lifekit-hq/ui';

import {type RecommendationDto} from '../../../shared/models/recommendation/recommendation.model';
import {type OutcomeTone, RecommendationUtils} from '../utils/recommendation.utils';

@Pipe({name: 'recommendationSize'})
export class RecommendationSizePipe implements PipeTransform {
  public transform(rec: RecommendationDto): string {
    return RecommendationUtils.sizeLine(rec);
  }
}

@Pipe({name: 'recommendationRowValue'})
export class RecommendationRowValuePipe implements PipeTransform {
  public transform(rec: RecommendationDto): string {
    return RecommendationUtils.rowValue(rec);
  }
}

@Pipe({name: 'recommendationOutcome'})
export class RecommendationOutcomePipe implements PipeTransform {
  public transform(rec: RecommendationDto): string {
    return RecommendationUtils.outcome(rec);
  }
}

@Pipe({name: 'recommendationExcess'})
export class RecommendationExcessPipe implements PipeTransform {
  public transform(rec: RecommendationDto): string {
    return RecommendationUtils.excessLine(rec);
  }
}

@Pipe({name: 'recommendationExcessFigure'})
export class RecommendationExcessFigurePipe implements PipeTransform {
  public transform(rec: RecommendationDto): string {
    return RecommendationUtils.excessFigure(rec);
  }
}

@Pipe({name: 'recommendationExcessBasis'})
export class RecommendationExcessBasisPipe implements PipeTransform {
  public transform(rec: RecommendationDto): string {
    return RecommendationUtils.excessBasis(rec);
  }
}

@Pipe({name: 'recommendationFacts'})
export class RecommendationFactsPipe implements PipeTransform {
  public transform(rec: RecommendationDto): string[] {
    return RecommendationUtils.rowFacts(rec);
  }
}

@Pipe({name: 'recommendationExcessTone'})
export class RecommendationExcessTonePipe implements PipeTransform {
  public transform(rec: RecommendationDto): Nullable<OutcomeTone> {
    return RecommendationUtils.excessTone(rec);
  }
}

@Pipe({name: 'orderLines'})
export class OrderLinesPipe implements PipeTransform {
  public transform(orderText: Nullable<string>): string[] {
    return RecommendationUtils.orderLines(orderText);
  }
}

@Pipe({name: 'recommendationVenue'})
export class RecommendationVenuePipe implements PipeTransform {
  public transform(rec: RecommendationDto): string {
    return RecommendationUtils.venue(rec);
  }
}
