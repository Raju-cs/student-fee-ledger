import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import { api } from './api';
import type { Branch } from './types';

// The list of branches, loaded once and shared by every screen.
// Each form (admission, payment, report) has its own branch dropdown.

interface BranchState {
  branches: Branch[];
  reloadBranches: () => void;
}

const BranchContext = createContext<BranchState>(null!);

export function BranchProvider({ children }: { children: ReactNode }) {
  const [branches, setBranches] = useState<Branch[]>([]);

  const reloadBranches = () => {
    api.get<Branch[]>('/branches').then(setBranches).catch(() => setBranches([]));
  };

  useEffect(reloadBranches, []);

  return <BranchContext.Provider value={{ branches, reloadBranches }}>{children}</BranchContext.Provider>;
}

// eslint-disable-next-line react-refresh/only-export-components
export const useBranch = () => useContext(BranchContext);
