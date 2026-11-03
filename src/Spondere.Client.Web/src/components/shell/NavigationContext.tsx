import { createContext, useContext, type ReactElement, type ReactNode } from 'react';
import type { EventStream } from '../../types/entities';

// Every destination the shell can open, as one capability.
//
// These are navigation, not layout data: a surface that opens an instance's
// config knows what a config viewport is, and the layout that happens to host
// that surface has no opinion about it. They arrive through context for the same
// reason the hub connections do - the shell owns the model they act on, and a
// surface reads the capability where it is used rather than receiving it through
// every component between.
export interface Navigation {
  // Opens a stream's viewport. The caller holds the entity.
  openStream: (stream: EventStream) => void;
  openProject: (projectId: string, name: string) => void;
  openConfig: (instanceId: string, archetypeId: string, title: string) => void;
  openArchetypeEditor: (archetypeId: string, name: string) => void;
  // Switches to the archetype catalog and blinks the row.
  showArchetype: (archetypeId: string) => void;
  // Switches to the instance catalog, scoped to one archetype.
  showInstancesOfArchetype: (archetypeId: string) => void;
}

const NavigationContext = createContext<Navigation | null>(null);

// Provides the shell's navigation to every surface beneath it.
export function NavigationProvider({
  navigation,
  children,
}: {
  navigation: Navigation;
  children: ReactNode;
}): ReactElement {
  return <NavigationContext.Provider value={navigation}>{children}</NavigationContext.Provider>;
}

// Reads the shell's navigation. A surface rendered outside the shell is a wiring
// defect, so a missing provider throws rather than silently doing nothing.
export function useNavigation(): Navigation {
  const navigation = useContext(NavigationContext);

  if (!navigation) throw new Error('A surface asked for navigation outside the shell that provides it.');

  return navigation;
}
