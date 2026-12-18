// Same shape as the backend DTOs. All money is whole taka.

export interface Branch {
  id: number;
  code: string;
  name: string;
}

export interface Course {
  id: number;
  name: string;
  fee: number;
}

export interface Program {
  id: number;
  name: string;
  courses: Course[];
}

export interface FeeLine {
  courseId: number;
  courseName: string;
  fee: number;
  discountAmount: number;
  netPayable: number;
}

export interface StudentListItem {
  id: number;
  name: string;
  mobile: string;
  programName: string;
  admissionBranchName: string;
  netPayable: number;
  totalPaid: number;
  due: number;
}

export interface Reversal {
  id: number;
  reason: string;
  reversedAt: string;
}

export interface Payment {
  id: number;
  receiptNumber: string;
  amount: number;
  branchName: string;
  receivedAt: string;
  isReversed: boolean;
  reversal: Reversal | null;
}

export interface Student {
  id: number;
  name: string;
  mobile: string;
  programName: string;
  admissionBranchName: string;
  admittedAt: string;
  discountPercent: number;
  totalFee: number;
  discountAmount: number;
  netPayable: number;
  totalPaid: number;
  due: number;
  courses: FeeLine[];
  payments: Payment[];
}

export interface Receipt {
  paymentId: number;
  receiptNumber: string;
  amount: number;
  dueAfterPayment: number;
}

export interface DailyCollection {
  branchName: string | null; // null = all branches
  date: string;
  paymentsTotal: number;
  reversalsTotal: number;
  netCollection: number;
  payments: {
    paymentId: number;
    receiptNumber: string;
    studentName: string;
    branchName: string;
    amount: number;
    receivedAt: string;
    reversedLater: boolean;
  }[];
  reversals: {
    reversalId: number;
    paymentId: number;
    receiptNumber: string;
    studentName: string;
    branchName: string;
    amount: number;
    reversedAt: string;
    reason: string;
  }[];
}
