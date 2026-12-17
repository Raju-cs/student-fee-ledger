import type {
  AdmissionQuote,
  Branch,
  Course,
  DailyCollection,
  DashboardSummary,
  PagedResult,
  ProblemDetails,
  Program,
  Receipt,
  Reversal,
  StudentLedger,
  StudentListItem,
} from '../types/api';

const BASE_URL = (import.meta.env.VITE_API_BASE_URL as string | undefined) ?? '/api';

/** Error carrying the API's problem details so screens can show a readable message. */
export class ApiError extends Error {
  readonly status: number;
  readonly code?: string;
  readonly fieldErrors: Record<string, string[]>;

  constructor(status: number, problem: ProblemDetails | null, fallback: string) {
    super(problem?.detail || problem?.title || fallback);
    this.status = status;
    this.code = problem?.code;
    this.fieldErrors = problem?.errors ?? {};
  }

  /** First error message for a field (case-insensitive key match). */
  field(name: string): string | undefined {
    const key = Object.keys(this.fieldErrors).find((k) => k.toLowerCase() === name.toLowerCase());
    return key ? this.fieldErrors[key][0] : undefined;
  }
}

async function request<T>(method: string, path: string, body?: unknown, headers?: Record<string, string>): Promise<T> {
  let response: Response;
  try {
    response = await fetch(`${BASE_URL}${path}`, {
      method,
      headers: { 'Content-Type': 'application/json', Accept: 'application/json', ...headers },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiError(0, null, 'Cannot reach the server. Check that the backend is running and try again.');
  }

  const text = await response.text();
  let json: unknown = null;
  if (text) {
    try {
      json = JSON.parse(text);
    } catch {
      json = null;
    }
  }

  if (!response.ok) {
    throw new ApiError(response.status, json as ProblemDetails | null, `Request failed (${response.status}).`);
  }
  return json as T;
}

const qs = (params: Record<string, string | number | boolean | undefined | null>) => {
  const s = new URLSearchParams();
  Object.entries(params).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== '') s.set(k, String(v));
  });
  const str = s.toString();
  return str ? `?${str}` : '';
};

export const api = {
  listBranches: () => request<Branch[]>('GET', '/branches'),
  createBranch: (body: { name: string; code?: string }) => request<Branch>('POST', '/branches', body),

  listPrograms: () => request<Program[]>('GET', '/programs'),
  createProgram: (body: { name: string; courses: { name: string; fee: number }[]; existingCourseIds?: number[] }) =>
    request<Program>('POST', '/programs', body),
  updateCourseFee: (courseId: number, fee: number) => request<Course>('PATCH', `/courses/${courseId}`, { fee }),

  quoteAdmission: (body: { programId: number; courseIds: number[]; discountPercent: number }) =>
    request<AdmissionQuote>('POST', '/students/quote', body),
  admitStudent: (body: {
    name: string;
    mobile: string;
    branchId: number;
    programId: number;
    courseIds: number[];
    discountPercent: number;
    expectedNetPayable?: number;
  }) => request<StudentLedger>('POST', '/students', body),
  listStudents: (params: { search?: string; hasDue?: boolean; page?: number; pageSize?: number }) =>
    request<PagedResult<StudentListItem>>('GET', `/students${qs(params)}`),
  getStudent: (id: number) => request<StudentLedger>('GET', `/students/${id}`),

  receivePayment: (
    studentId: number,
    body: { branchId: number; amount: number; receivedAt?: string },
    idempotencyKey: string,
  ) => request<Receipt>('POST', `/students/${studentId}/payments`, body, { 'Idempotency-Key': idempotencyKey }),
  getReceipt: (paymentId: number) => request<Receipt>('GET', `/payments/${paymentId}`),
  reversePayment: (paymentId: number, body: { reason: string; branchId?: number }, idempotencyKey: string) =>
    request<Reversal>('POST', `/payments/${paymentId}/reversal`, body, { 'Idempotency-Key': idempotencyKey }),

  dailyCollection: (branchId: number, date: string) =>
    request<DailyCollection>('GET', `/branches/${branchId}/collections${qs({ date })}`),
  dashboard: () => request<DashboardSummary>('GET', '/dashboard/summary'),
};

export function newIdempotencyKey(): string {
  if (typeof crypto !== 'undefined' && 'randomUUID' in crypto) return crypto.randomUUID();
  // Fallback for non-secure contexts (plain http on a LAN IP).
  return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, (c) => {
    const r = (Math.random() * 16) | 0;
    return (c === 'x' ? r : (r & 0x3) | 0x8).toString(16);
  });
}

export function errorMessage(error: unknown): string {
  if (error instanceof ApiError) return error.message;
  if (error instanceof Error) return error.message;
  return 'Something went wrong.';
}
