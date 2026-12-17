import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import type { Branch } from '../types/api';
import { useBranches } from './queries';

interface BranchContextValue {
  branches: Branch[];
  selectedBranch: Branch | null;
  selectBranch: (id: number) => void;
  isLoading: boolean;
}

const BranchContext = createContext<BranchContextValue | null>(null);
const STORAGE_KEY = 'sfl.selectedBranchId';

function readStoredId(): number | null {
  try {
    const v = localStorage.getItem(STORAGE_KEY);
    return v ? Number(v) : null;
  } catch {
    return null;
  }
}

/** The cashier's working branch (no login in this system): chosen in the header, remembered per browser. */
export function BranchProvider({ children }: { children: ReactNode }) {
  const { data: branches = [], isLoading } = useBranches();
  const [selectedId, setSelectedId] = useState<number | null>(readStoredId);

  useEffect(() => {
    if (branches.length === 0) return;
    if (selectedId === null || !branches.some((b) => b.id === selectedId)) {
      setSelectedId(branches[0].id);
    }
  }, [branches, selectedId]);

  useEffect(() => {
    try {
      if (selectedId !== null) localStorage.setItem(STORAGE_KEY, String(selectedId));
    } catch {
      /* storage unavailable: selection just isn't remembered */
    }
  }, [selectedId]);

  const value = useMemo<BranchContextValue>(
    () => ({
      branches,
      selectedBranch: branches.find((b) => b.id === selectedId) ?? null,
      selectBranch: setSelectedId,
      isLoading,
    }),
    [branches, selectedId, isLoading],
  );

  return <BranchContext.Provider value={value}>{children}</BranchContext.Provider>;
}

// eslint-disable-next-line react-refresh/only-export-components
export function useBranch(): BranchContextValue {
  const ctx = useContext(BranchContext);
  if (!ctx) throw new Error('useBranch must be used inside BranchProvider');
  return ctx;
}
