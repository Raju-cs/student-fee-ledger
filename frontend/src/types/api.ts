// Mirrors the backend DTOs. Money values are whole taka (integers).

export interface Branch {
  id: number;
  code: string;
  name: string;
  createdAt: string;
}

export interface Course {
  id: number;
  name: string;
  fee: number;
  updatedAt: string;
}

export interface Program {
  id: number;
  name: string;
  createdAt: string;
  courses: Course[];
}

export interface FeeLine {
  courseId: number;
  courseName: string;
  fee: number;
  discountAmount: number;
  netPayable: number;
}

export interface AdmissionQuote {
  programId: number;
  discountPercent: number;
  totalFee: number;
  totalDiscount: number;
  netPayable: number;
  courses: FeeLine[];
}

export interface StudentListItem {
  id: number;
  name: string;
  mobile: string;
  programId: number;
  programName: string;
  admissionBranchId: number;
  admissionBranchName: string;
  netPayable: number;
  totalPaid: number;
  due: number;
  admittedAt: string;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface Reversal {
  id: number;
  paymentId: number;
  reason: string;
  reversedAt: string;
  performedAtBranchId: number | null;
  performedAtBranchName: string | null;
}

export interface LedgerPayment {
  id: number;
  receiptNumber: string;
  amount: number;
  branchId: number;
  branchName: string;
  receivedAt: string;
  recordedAt: string;
  dueAfterPayment: number;
  isReversed: boolean;
  reversal: Reversal | null;
}

export interface StudentLedger {
  id: number;
  name: string;
  mobile: string;
  programId: number;
  programName: string;
  admissionBranchId: number;
  admissionBranchName: string;
  admittedAt: string;
  discountPercent: number;
  totalFee: number;
  discountAmount: number;
  netPayable: number;
  totalReceived: number;
  totalReversed: number;
  totalPaid: number;
  due: number;
  courses: FeeLine[];
  payments: LedgerPayment[];
}

export interface Receipt {
  paymentId: number;
  receiptNumber: string;
  amount: number;
  receivedAt: string;
  recordedAt: string;
  dueAfterPayment: number;
  branchId: number;
  branchCode: string;
  branchName: string;
  studentId: number;
  studentName: string;
  studentMobile: string;
  programName: string;
  studentNetPayable: number;
  reversal: Reversal | null;
}

export interface CollectionPayment {
  paymentId: number;
  receiptNumber: string;
  studentId: number;
  studentName: string;
  amount: number;
  receivedAt: string;
  reversedLater: boolean;
  reversedAt: string | null;
}

export interface CollectionReversal {
  reversalId: number;
  paymentId: number;
  receiptNumber: string;
  studentId: number;
  studentName: string;
  amount: number;
  originalReceivedAt: string;
  reversedAt: string;
  reason: string;
}

export interface DailyCollection {
  branchId: number;
  branchCode: string;
  branchName: string;
  date: string;
  timeZone: string;
  rangeStartUtc: string;
  rangeEndUtc: string;
  paymentCount: number;
  paymentsTotal: number;
  reversalCount: number;
  reversalsTotal: number;
  netCollection: number;
  payments: CollectionPayment[];
  reversals: CollectionReversal[];
}

export interface BranchToday {
  branchId: number;
  branchCode: string;
  branchName: string;
  received: number;
  reversed: number;
  net: number;
}

export interface ProgramDue {
  programId: number;
  programName: string;
  studentCount: number;
  totalPayable: number;
  totalPaid: number;
  due: number;
}

export interface DashboardSummary {
  today: string;
  studentCount: number;
  totalPayable: number;
  totalCollected: number;
  outstandingDue: number;
  todayReceived: number;
  todayReversed: number;
  todayNet: number;
  branches: BranchToday[];
  programs: ProgramDue[];
}

/** RFC 7807 problem details returned by the API. */
export interface ProblemDetails {
  title?: string;
  status?: number;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
}
