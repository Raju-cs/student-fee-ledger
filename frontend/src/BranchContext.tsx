import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import { api } from './api';
import type { Branch } from './types';

// There is no login, so the cashier picks the branch they work at from the top bar.
// We remember it in localStorage.

interface BranchState {
  branches: Branch[];
  branch: Branch | null;
  setBranchId: (id: number) => void;
  reloadBranches: () => void;
}

const BranchContext = createContext<BranchState>(null!);

export function BranchProvider({ children }: { children: ReactNode }) {
  const [branches, setBranches] = useState<Branch[]>([]);
  const [branchId, setBranchId] = useState(Number(localStorage.getItem('branchId')) || 0);

  const reloadBranches = () => {
    api.get<Branch[]>('/branches').then(setBranches).catch(() => setBranches([]));
  };

  useEffect(reloadBranches, []);

  useEffect(() => {
    if (branchId) localStorage.setItem('branchId', String(branchId));
  }, [branchId]);

  // fall back to the first branch if nothing (or a deleted one) was saved
  const branch = branches.find((b) => b.id === branchId) ?? branches[0] ?? null;

  return (
    <BranchContext.Provider value={{ branches, branch, setBranchId, reloadBranches }}>{children}</BranchContext.Provider>
  );
}

// eslint-disable-next-line react-refresh/only-export-components
export const useBranch = () => useContext(BranchContext);
