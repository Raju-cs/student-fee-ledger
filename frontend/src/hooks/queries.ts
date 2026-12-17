import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api } from '../services/api';

export const queryKeys = {
  branches: ['branches'] as const,
  programs: ['programs'] as const,
  students: (params: object) => ['students', params] as const,
  studentsAll: ['students'] as const,
  student: (id: number) => ['student', id] as const,
  receipt: (id: number) => ['receipt', id] as const,
  collection: (branchId: number, date: string) => ['collection', branchId, date] as const,
  collectionsAll: ['collection'] as const,
  dashboard: ['dashboard'] as const,
};

export const useBranches = () => useQuery({ queryKey: queryKeys.branches, queryFn: api.listBranches, staleTime: 60_000 });

export const usePrograms = () => useQuery({ queryKey: queryKeys.programs, queryFn: api.listPrograms, staleTime: 60_000 });

export const useStudents = (params: { search?: string; hasDue?: boolean; page: number; pageSize: number }) =>
  useQuery({
    queryKey: queryKeys.students(params),
    queryFn: () => api.listStudents(params),
    placeholderData: keepPreviousData,
  });

export const useStudent = (id: number) =>
  useQuery({ queryKey: queryKeys.student(id), queryFn: () => api.getStudent(id), enabled: Number.isFinite(id) });

export const useReceipt = (id: number) =>
  useQuery({ queryKey: queryKeys.receipt(id), queryFn: () => api.getReceipt(id), enabled: Number.isFinite(id) });

export const useDailyCollection = (branchId: number | undefined, date: string) =>
  useQuery({
    queryKey: queryKeys.collection(branchId ?? 0, date),
    queryFn: () => api.dailyCollection(branchId!, date),
    enabled: !!branchId && /^\d{4}-\d{2}-\d{2}$/.test(date),
  });

export const useDashboard = () => useQuery({ queryKey: queryKeys.dashboard, queryFn: api.dashboard, refetchInterval: 30_000 });
