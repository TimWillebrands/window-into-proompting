import { createContext, useContext } from 'react';
import type { WorksOverview } from '../../api/model/worksOverview';
import type { WorksPlace } from './works-lib';

interface WorksDesk {
    works: WorksOverview;
    now: number;
    playerId: string | null;
    onAuto: boolean;
    isAdmin: boolean;
    go: (place: WorksPlace) => void;
}

export const ON_AUTO =
    'Your character is on auto and acts on their own. Take over from the Start menu to do this yourself.';

const WorksContext = createContext<WorksDesk | null>(null);

export const WorksProvider = WorksContext.Provider;

export function useWorksDesk(): WorksDesk {
    const desk = useContext(WorksContext);
    if (!desk) throw new Error('useWorksDesk needs a WorksProvider');
    return desk;
}
