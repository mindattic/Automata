import { createContext, use } from "react";

/** The tree's selected row: a collection, a task in it, or one of its steps. */
export interface Selection {
  readonly collectionId: string | null;
  readonly taskId: string | null;
  readonly stepId: string | null;
}

export const NOTHING: Selection = { collectionId: null, taskId: null, stepId: null };

export interface SelectionValue {
  readonly selection: Selection;
  readonly select: (selection: Selection) => void;
}

export const SelectionContext = createContext<SelectionValue>({ selection: NOTHING, select: () => undefined });

/** What is selected in the sidebar, for the toolbar and every tab. A row that is gone is not selected. */
export const useSelection = (): SelectionValue => use(SelectionContext);
