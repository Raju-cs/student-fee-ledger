import { useCallback, useEffect, useState } from 'react';
import { useParams } from 'react-router-dom';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Grid2 as Grid,
  MenuItem,
  Paper,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import { api, errorText, newKey } from '../api';
import { useBranch } from '../BranchContext';
import { formatDateTime, taka } from '../utils';
import type { Payment, Receipt, Student } from '../types';

export default function StudentDetailPage() {
  const { id } = useParams();
  const { branches } = useBranch();
  const [student, setStudent] = useState<Student | null>(null);
  const [loadError, setLoadError] = useState('');

  // payment form
  const [branchId, setBranchId] = useState(0);
  const [amount, setAmount] = useState('');
  const [paymentKey, setPaymentKey] = useState(newKey);
  const [paying, setPaying] = useState(false);
  const [payError, setPayError] = useState('');
  const [lastReceipt, setLastReceipt] = useState<Receipt | null>(null);

  // reverse dialog
  const [reversing, setReversing] = useState<Payment | null>(null);
  const [reason, setReason] = useState('');
  const [reverseKey, setReverseKey] = useState(newKey);
  const [reverseError, setReverseError] = useState('');

  const load = useCallback(() => {
    api
      .get<Student>(`/students/${id}`)
      .then(setStudent)
      .catch((err) => setLoadError(errorText(err)));
  }, [id]);

  useEffect(load, [load]);

  async function handlePay(e: React.FormEvent) {
    e.preventDefault();
    if (!branchId) return setPayError('Please select the branch collecting this payment.');
    setPaying(true);
    setPayError('');
    try {
      const receipt = await api.post<Receipt>(
        `/students/${id}/payments`,
        { branchId, amount: Number(amount) },
        { 'Idempotency-Key': paymentKey },
      );
      setLastReceipt(receipt);
      setAmount('');
      setPaymentKey(newKey()); // next payment gets a new key
      load();
    } catch (err) {
      // keep the same key, so pressing the button again is a safe retry
      setPayError(errorText(err));
      load();
    } finally {
      setPaying(false);
    }
  }

  async function handleReverse() {
    if (!reversing) return;
    setReverseError('');
    try {
      await api.post(`/payments/${reversing.id}/reversal`, { reason }, { 'Idempotency-Key': reverseKey });
      closeReverse();
      load();
    } catch (err) {
      setReverseError(errorText(err));
    }
  }

  function openReverse(p: Payment) {
    setReversing(p);
    setReason('');
    setReverseError('');
    setReverseKey(newKey());
  }

  function closeReverse() {
    setReversing(null);
  }

  if (loadError) return <Alert severity="error">{loadError}</Alert>;
  if (!student) return <p>Loading...</p>;

  return (
    <>
      <Typography variant="h5">{student.name}</Typography>
      <Typography color="text.secondary" mb={2}>
        ID {student.id} | {student.mobile} | {student.programName} | Admitted {formatDateTime(student.admittedAt)} at{' '}
        {student.admissionBranchName}
      </Typography>

      <Paper sx={{ p: 2, mb: 3 }}>
        <Stack direction="row" gap={4} flexWrap="wrap">
          <div>Total fee: <b>{taka(student.totalFee)}</b></div>
          <div>Discount ({student.discountPercent}%): <b>{taka(student.discountAmount)}</b></div>
          <div>Payable: <b>{taka(student.netPayable)}</b></div>
          <div>Paid: <b>{taka(student.totalPaid)}</b></div>
          <div>
            Due: <b style={{ color: student.due > 0 ? '#d32f2f' : '#2e7d32' }}>{taka(student.due)}</b>
          </div>
        </Stack>
      </Paper>

      <Grid container spacing={3}>
        <Grid size={{ xs: 12, md: 8 }}>
          <Typography variant="h6" mb={1}>
            Courses
          </Typography>
          <Paper sx={{ mb: 3 }}>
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
                {student.courses.map((c) => (
                  <TableRow key={c.courseId}>
                    <TableCell>{c.courseName}</TableCell>
                    <TableCell align="right">{taka(c.fee)}</TableCell>
                    <TableCell align="right">{taka(c.discountAmount)}</TableCell>
                    <TableCell align="right">{taka(c.netPayable)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </Paper>

          <Typography variant="h6" mb={1}>
            Payments
          </Typography>
          <Paper>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>Receipt No</TableCell>
                  <TableCell>Date</TableCell>
                  <TableCell>Branch</TableCell>
                  <TableCell align="right">Amount</TableCell>
                  <TableCell />
                </TableRow>
              </TableHead>
              <TableBody>
                {student.payments.map((p) => (
                  <TableRow key={p.id}>
                    <TableCell>
                      {p.receiptNumber}
                      {p.reversal && (
                        <div style={{ color: '#d32f2f', fontSize: 12 }}>
                          Reversed on {formatDateTime(p.reversal.reversedAt)} - {p.reversal.reason}
                        </div>
                      )}
                    </TableCell>
                    <TableCell>{formatDateTime(p.receivedAt)}</TableCell>
                    <TableCell>{p.branchName}</TableCell>
                    <TableCell align="right" style={p.isReversed ? { textDecoration: 'line-through' } : undefined}>
                      {taka(p.amount)}
                    </TableCell>
                    <TableCell align="right">
                      {!p.isReversed && (
                        <Button size="small" color="error" onClick={() => openReverse(p)}>
                          Reverse
                        </Button>
                      )}
                    </TableCell>
                  </TableRow>
                ))}
                {student.payments.length === 0 && (
                  <TableRow>
                    <TableCell colSpan={5} align="center">
                      No payments yet
                    </TableCell>
                  </TableRow>
                )}
              </TableBody>
            </Table>
          </Paper>
        </Grid>

        <Grid size={{ xs: 12, md: 4 }}>
          <Typography variant="h6" mb={1}>
            Receive Payment
          </Typography>
          <Paper sx={{ p: 2 }}>
            {student.due <= 0 ? (
              <Alert severity="success">Fully paid. No due left.</Alert>
            ) : (
              <form onSubmit={handlePay}>
                <Stack gap={2}>
                  <TextField
                    select
                    label="Collecting branch"
                    value={branchId || ''}
                    onChange={(e) => {
                      setBranchId(Number(e.target.value));
                      setPaymentKey(newKey()); // a different payment, so a new key
                    }}
                    required
                  >
                    {branches.map((b) => (
                      <MenuItem key={b.id} value={b.id}>
                        {b.code} - {b.name}
                      </MenuItem>
                    ))}
                  </TextField>
                  <TextField
                    label="Amount"
                    type="number"
                    value={amount}
                    onChange={(e) => {
                      setAmount(e.target.value);
                      setPaymentKey(newKey());
                    }}
                    helperText={`Due: ${taka(student.due)}`}
                    required
                    slotProps={{ htmlInput: { min: 1, max: student.due, step: 1 } }}
                  />
                  {payError && <Alert severity="error">{payError}</Alert>}
                  <Button type="submit" variant="contained" disabled={paying || !branchId}>
                    {paying ? 'Saving...' : 'Receive'}
                  </Button>
                </Stack>
              </form>
            )}
            {lastReceipt && (
              <Alert severity="success" sx={{ mt: 2 }}>
                Saved. Receipt no <b>{lastReceipt.receiptNumber}</b>, due now {taka(lastReceipt.dueAfterPayment)}.
              </Alert>
            )}
          </Paper>
        </Grid>
      </Grid>

      <Dialog open={!!reversing} onClose={closeReverse} fullWidth maxWidth="sm">
        <DialogTitle>Reverse payment {reversing?.receiptNumber}</DialogTitle>
        <DialogContent>
          <Typography mb={2}>
            Amount {reversing && taka(reversing.amount)} will be added back to the due. This can't be undone.
          </Typography>
          <TextField
            label="Reason"
            fullWidth
            multiline
            rows={2}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
          />
          {reverseError && <Alert severity="error" sx={{ mt: 2 }}>{reverseError}</Alert>}
        </DialogContent>
        <DialogActions>
          <Button onClick={closeReverse}>Cancel</Button>
          <Button color="error" variant="contained" disabled={!reason.trim()} onClick={handleReverse}>
            Reverse
          </Button>
        </DialogActions>
      </Dialog>
    </>
  );
}
