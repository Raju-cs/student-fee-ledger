import { useMemo, useState } from 'react';
import { Link as RouterLink, useLocation, useParams } from 'react-router-dom';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  AlertTitle,
  Box,
  Button,
  Card,
  CardContent,
  CardHeader,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  FormControlLabel,
  Grid2 as Grid,
  InputAdornment,
  Stack,
  Switch,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableFooter,
  TableHead,
  TableRow,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import { queryKeys, useStudent } from '../hooks/queries';
import { useBranch } from '../hooks/useBranch';
import { api, ApiError, newIdempotencyKey } from '../services/api';
import { EmptyState, ErrorAlert, Loading, PageHeader, StatCard } from '../components/common';
import { dhakaLocalInputToIso, formatDateTime, nowInDhakaLocalInput, taka } from '../utils/format';
import type { LedgerPayment, Receipt, StudentLedger } from '../types/api';

function useInvalidateFinancials(studentId: number) {
  const queryClient = useQueryClient();
  return () => {
    queryClient.invalidateQueries({ queryKey: queryKeys.student(studentId) });
    queryClient.invalidateQueries({ queryKey: queryKeys.studentsAll });
    queryClient.invalidateQueries({ queryKey: queryKeys.dashboard });
    queryClient.invalidateQueries({ queryKey: queryKeys.collectionsAll });
  };
}

function PaymentForm({ student }: { student: StudentLedger }) {
  const { selectedBranch } = useBranch();
  const invalidate = useInvalidateFinancials(student.id);
  const [amount, setAmount] = useState('');
  const [backdate, setBackdate] = useState(false);
  const [receivedAt, setReceivedAt] = useState(nowInDhakaLocalInput);
  const [lastReceipt, setLastReceipt] = useState<Receipt | null>(null);
  const [attempt, setAttempt] = useState(0);

  const amountNumber = /^\d+$/.test(amount.trim()) ? Number(amount) : NaN;
  const amountError =
    amount.trim() === ''
      ? undefined
      : !Number.isInteger(amountNumber) || amountNumber <= 0
        ? 'Enter a whole taka amount greater than 0'
        : amountNumber > student.due
          ? `Cannot exceed the due of ${taka(student.due)}`
          : undefined;

  // One idempotency key per intended payment: a double click or a retry after a network error
  // reuses it (server returns the original receipt); changing the payment details makes a new one.
  const idempotencyKey = useMemo(
    () => newIdempotencyKey(),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [amount, backdate, receivedAt, selectedBranch?.id, attempt],
  );

  const pay = useMutation({
    mutationFn: () =>
      api.receivePayment(
        student.id,
        {
          branchId: selectedBranch!.id,
          amount: amountNumber,
          receivedAt: backdate ? dhakaLocalInputToIso(receivedAt) : undefined,
        },
        idempotencyKey,
      ),
    onSuccess: (receipt) => {
      setLastReceipt(receipt);
      setAmount('');
      setBackdate(false);
      setAttempt((a) => a + 1);
      invalidate();
    },
    onError: (e) => {
      if (e instanceof ApiError && (e.status === 422 || e.status === 409)) invalidate();
    },
  });

  if (student.due <= 0) {
    return (
      <Alert severity="success">
        <AlertTitle>Fully paid</AlertTitle>
        This student has no outstanding due.
        {lastReceipt && <ReceiptNotice receipt={lastReceipt} />}
      </Alert>
    );
  }

  const canSubmit = !!selectedBranch && !amountError && Number.isFinite(amountNumber) && !pay.isPending;

  return (
    <Box
      component="form"
      noValidate
      onSubmit={(e) => {
        e.preventDefault();
        if (canSubmit) pay.mutate();
      }}
    >
      <Stack gap={2}>
        {!selectedBranch && <Alert severity="warning">Select your working branch in the header before receiving payments.</Alert>}
        {selectedBranch && (
          <Typography variant="body2" color="text.secondary">
            Collecting at <strong>{selectedBranch.code} · {selectedBranch.name}</strong>
          </Typography>
        )}
        <TextField
          label="Amount"
          value={amount}
          onChange={(e) => setAmount(e.target.value.replace(/[^\d]/g, ''))}
          error={!!amountError}
          helperText={amountError ?? `Due now: ${taka(student.due)}`}
          slotProps={{
            input: { startAdornment: <InputAdornment position="start">৳</InputAdornment> },
            htmlInput: { inputMode: 'numeric' },
          }}
        />
        <Stack direction="row" gap={1} flexWrap="wrap">
          <Button size="small" variant="outlined" onClick={() => setAmount(String(student.due))}>
            Full due ({taka(student.due)})
          </Button>
        </Stack>
        <FormControlLabel
          control={<Switch checked={backdate} onChange={(e) => setBackdate(e.target.checked)} />}
          label="Money was received earlier"
        />
        {backdate && (
          <TextField
            type="datetime-local"
            label="Received at (Bangladesh time)"
            value={receivedAt}
            onChange={(e) => setReceivedAt(e.target.value)}
            slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: nowInDhakaLocalInput() } }}
            helperText="Cannot be in the future"
          />
        )}
        {pay.error && <ErrorAlert error={pay.error} title="Payment not saved" />}
        <Button type="submit" variant="contained" size="large" disabled={!canSubmit}>
          {pay.isPending ? 'Saving payment…' : Number.isFinite(amountNumber) && !amountError ? `Receive ${taka(amountNumber)}` : 'Receive payment'}
        </Button>
        {lastReceipt && (
          <Alert severity="success">
            <ReceiptNotice receipt={lastReceipt} />
          </Alert>
        )}
      </Stack>
    </Box>
  );
}

function ReceiptNotice({ receipt }: { receipt: Receipt }) {
  return (
    <Box>
      Payment of <strong>{taka(receipt.amount)}</strong> saved. Receipt <strong>{receipt.receiptNumber}</strong>.{' '}
      <Button size="small" component={RouterLink} to={`/receipts/${receipt.paymentId}`}>
        View / print receipt
      </Button>
    </Box>
  );
}

function ReverseDialog({ payment, studentId, onClose }: { payment: LedgerPayment; studentId: number; onClose: () => void }) {
  const { selectedBranch } = useBranch();
  const invalidate = useInvalidateFinancials(studentId);
  const [reason, setReason] = useState('');
  const [key] = useState(newIdempotencyKey);

  const reverse = useMutation({
    mutationFn: () => api.reversePayment(payment.id, { reason: reason.trim(), branchId: selectedBranch?.id }, key),
    onSuccess: () => {
      invalidate();
      onClose();
    },
    onError: (e) => {
      if (e instanceof ApiError && e.status === 409) invalidate();
    },
  });

  return (
    <Dialog open onClose={reverse.isPending ? undefined : onClose} fullWidth maxWidth="sm">
      <form
        onSubmit={(e) => {
          e.preventDefault();
          if (reason.trim() && !reverse.isPending) reverse.mutate();
        }}
      >
        <DialogTitle>Reverse payment {payment.receiptNumber}</DialogTitle>
        <DialogContent>
          <DialogContentText mb={2}>
            {taka(payment.amount)} received {formatDateTime(payment.receivedAt)} at {payment.branchName}. The original payment and
            receipt stay in the history; the amount is added back to the student's due. A payment can only be reversed once.
          </DialogContentText>
          <TextField
            autoFocus
            fullWidth
            multiline
            minRows={2}
            label="Reason (required)"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 500 } }}
            helperText={`${reason.length}/500`}
          />
          {reverse.error && <ErrorAlert error={reverse.error} title="Reversal not saved" />}
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={reverse.isPending}>
            Cancel
          </Button>
          <Button type="submit" color="error" variant="contained" disabled={!reason.trim() || reverse.isPending}>
            {reverse.isPending ? 'Reversing…' : `Reverse ${taka(payment.amount)}`}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}

export default function StudentDetailPage() {
  const { studentId } = useParams();
  const id = Number(studentId);
  const location = useLocation();
  const { data: s, isLoading, error, refetch } = useStudent(id);
  const [reversing, setReversing] = useState<LedgerPayment | null>(null);

  if (!Number.isFinite(id)) return <Alert severity="error">Invalid student link.</Alert>;
  if (isLoading) return <Loading />;
  if (error || !s) return <ErrorAlert error={error} onRetry={() => refetch()} title="Could not load this student" />;

  return (
    <>
      {(location.state as { admitted?: boolean } | null)?.admitted && (
        <Alert severity="success" sx={{ mb: 2 }}>
          Admission saved. You can receive the first payment now.
        </Alert>
      )}
      <PageHeader
        title={s.name}
        subtitle={`#${s.id} · ${s.mobile} · ${s.programName} · admitted ${formatDateTime(s.admittedAt)} at ${s.admissionBranchName}`}
        action={
          <Button component={RouterLink} to="/students">
            Back to students
          </Button>
        }
      />

      <Grid container spacing={2} mb={3}>
        <Grid size={{ xs: 6, md: 3 }}>
          <StatCard label="Total fee" value={taka(s.totalFee)} />
        </Grid>
        <Grid size={{ xs: 6, md: 3 }}>
          <StatCard label={`Discount (${s.discountPercent}%)`} value={taka(s.discountAmount)} />
        </Grid>
        <Grid size={{ xs: 6, md: 3 }}>
          <StatCard label="Paid" value={taka(s.totalPaid)} tone="success" hint={s.totalReversed > 0 ? `${taka(s.totalReversed)} reversed` : undefined} />
        </Grid>
        <Grid size={{ xs: 6, md: 3 }}>
          <StatCard label="Due" value={taka(s.due)} tone={s.due > 0 ? 'warning' : 'success'} hint={`of ${taka(s.netPayable)} payable`} />
        </Grid>
      </Grid>

      <Grid container spacing={3}>
        <Grid size={{ xs: 12, md: 7 }}>
          <Card variant="outlined" sx={{ mb: 3 }}>
            <CardHeader
              title="Course fees (locked at admission)"
              titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }}
            />
            <TableContainer>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>Course</TableCell>
                    <TableCell align="right">Fee</TableCell>
                    <TableCell align="right">Discount</TableCell>
                    <TableCell align="right">Payable</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {s.courses.map((c) => (
                    <TableRow key={c.courseId}>
                      <TableCell>{c.courseName}</TableCell>
                      <TableCell align="right">{taka(c.fee)}</TableCell>
                      <TableCell align="right">{taka(c.discountAmount)}</TableCell>
                      <TableCell align="right">{taka(c.netPayable)}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
                <TableFooter>
                  <TableRow>
                    <TableCell sx={{ fontWeight: 700, color: 'text.primary' }}>Total</TableCell>
                    <TableCell align="right" sx={{ fontWeight: 700, color: 'text.primary' }}>{taka(s.totalFee)}</TableCell>
                    <TableCell align="right" sx={{ fontWeight: 700, color: 'text.primary' }}>{taka(s.discountAmount)}</TableCell>
                    <TableCell align="right" sx={{ fontWeight: 700, color: 'text.primary' }}>{taka(s.netPayable)}</TableCell>
                  </TableRow>
                </TableFooter>
              </Table>
            </TableContainer>
          </Card>

          <Card variant="outlined">
            <CardHeader title="Payment history" titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }} />
            {s.payments.length === 0 ? (
              <EmptyState>No payments yet.</EmptyState>
            ) : (
              <TableContainer>
                <Table size="small">
                  <TableHead>
                    <TableRow>
                      <TableCell>Receipt</TableCell>
                      <TableCell>Received</TableCell>
                      <TableCell align="right">Amount</TableCell>
                      <TableCell align="right">Action</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {s.payments.map((p) => (
                      <TableRow key={p.id} sx={p.isReversed ? { bgcolor: 'action.hover' } : undefined}>
                        <TableCell>
                          <Button size="small" component={RouterLink} to={`/receipts/${p.id}`} sx={{ fontFamily: 'monospace', px: 0.5 }}>
                            {p.receiptNumber}
                          </Button>
                          {p.reversal && (
                            <Typography variant="caption" color="error" display="block">
                              Reversed {formatDateTime(p.reversal.reversedAt)}: {p.reversal.reason}
                            </Typography>
                          )}
                        </TableCell>
                        <TableCell>
                          {formatDateTime(p.receivedAt)}
                          <Typography variant="caption" color="text.secondary" display="block">
                            {p.branchName}
                          </Typography>
                        </TableCell>
                        <TableCell align="right" sx={p.isReversed ? { textDecoration: 'line-through', color: 'text.secondary' } : undefined}>
                          {taka(p.amount)}
                        </TableCell>
                        <TableCell align="right">
                          {p.isReversed ? (
                            <Chip size="small" label="Reversed" color="error" variant="outlined" />
                          ) : (
                            <Tooltip title="Reverse this payment (requires a reason)">
                              <Button size="small" color="error" onClick={() => setReversing(p)}>
                                Reverse
                              </Button>
                            </Tooltip>
                          )}
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableContainer>
            )}
          </Card>
        </Grid>

        <Grid size={{ xs: 12, md: 5 }}>
          <Card variant="outlined" sx={{ position: { md: 'sticky' }, top: { md: 88 } }}>
            <CardHeader title="Receive payment" titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }} />
            <CardContent sx={{ pt: 0 }}>
              <PaymentForm key={s.id} student={s} />
            </CardContent>
          </Card>
        </Grid>
      </Grid>

      {reversing && <ReverseDialog payment={reversing} studentId={s.id} onClose={() => setReversing(null)} />}
    </>
  );
}
