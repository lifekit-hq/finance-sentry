import {
  type CategorySection,
  type Institution,
} from '../../../../shared/models/wealth/wealth.model';

/** One institution row, with the section it is listed in: the section names what its rows are. */
export interface ListedInstitution {
  institution: Institution;
  section: CategorySection;
}
