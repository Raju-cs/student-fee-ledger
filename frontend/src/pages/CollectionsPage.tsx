import { useEffect, useState } from 'react';
import {
  Alert,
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
import { api, errorText } from '../api';
import { useBranch } from '../BranchContext';
import { formatDateTime, taka, todayInDhaka } from '../utils';
import type { DailyCollection } from '../types';

export default function CollectionsPage() {
  const { branches, branch } = useBranch();
  const [branchId, setBranchId] = useState(0);
  const [date, setDate] = useState(todayInDhaka());
  const [report, setReport] = useState<DailyCollection | null>(null);
  const [error, setError] = useState('');

  const selectedId = branchId || branch?.id || 0;

  useEffect(() => {
    if (!selectedId || !date) return;
    api
      .get<DailyCollection>(`/branches/${selectedId}/collections?date=${date}`)
      .then((r) => {
        setReport(r);
        setError('');
      })
      .catch((err) => setError(errorText(err)));
  }, [selectedId, date]);

  return (
    <>
      <Typography variant="h5" mb={2}>
        Daily Collection
      </Typography>

      <Stack direction="row" gap={2} mb={3}>
        <TextField
          select
          size="small"
          label="Branch"
          value={selectedId || ''}
          onChange={(e) => setBranchId(Number(e.target.value))}
          sx={{ width: 200 }}
        >
          {branches.map((b) => (
            <MenuItem key={b.id} value={b.id}>
              {b.code} - {b.name}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          size="small"
          type="date"
          label="Date"
          value={date}
          onChange={(e) => setDate(e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
        />
      </Stack>

      {error && <Alert severity="error">{error}</Alert>}

      {report && (
        <>
          <Paper sx={{ p: 2, mb: 3 }}>
            <Stack direction="row" gap={4}>
              <div>Received: <b>{taka(report.paymentsTotal)}</b></div>
              <div>Reversed: <b>{taka(report.reversalsTotal)}</b></div>
              <div>Net: <b>{taka(report.netCollection)}</b></div>
            </Stack>
          </Paper>

          <Typography variant="h6" mb={1}>
            Payments
          </Typography>
          <Paper sx={{ mb: 3 }}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>Time</TableCell>
                  <TableCell>Receipt No</TableCell>
                  <TableCell>Student</TableCell>
                  <TableCell align="right">Amount</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {report.payments.map((p) => (
                  <TableRow key={p.paymentId}>
                    <TableCell>{formatDateTime(p.receivedAt)}</TableCell>
                    <TableCell>
                      {p.receiptNumber}
                      {p.reversedLater && <span style={{ color: '#d32f2f' }}> (reversed later)</span>}
                    </TableCell>
                    <TableCell>{p.studentName}</TableCell>
                    <TableCell align="right">{taka(p.amount)}</TableCell>
                  </TableRow>
                ))}
                {report.payments.length === 0 && (
                  <TableRow>
                    <TableCell colSpan={4} align="center">No payments</TableCell>
                  </TableRow>
                )}
              </TableBody>
            </Table>
          </Paper>

          {/* reversals are shown on the day they were made, even if the payment was on an older day */}
          <Typography variant="h6" mb={1}>
            Reversals
          </Typography>
          <Paper>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell>Time</TableCell>
                  <TableCell>Receipt No</TableCell>
                  <TableCell>Student</TableCell>
                  <TableCell>Reason</TableCell>
                  <TableCell align="right">Amount</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {report.reversals.map((r) => (
                  <TableRow key={r.reversalId}>
                    <TableCell>{formatDateTime(r.reversedAt)}</TableCell>
                    <TableCell>{r.receiptNumber}</TableCell>
                    <TableCell>{r.studentName}</TableCell>
                    <TableCell>{r.reason}</TableCell>
                    <TableCell align="right">-{taka(r.amount)}</TableCell>
                  </TableRow>
                ))}
                {report.reversals.length === 0 && (
                  <TableRow>
                    <TableCell colSpan={5} align="center">No reversals</TableCell>
                  </TableRow>
                )}
              </TableBody>
            </Table>
          </Paper>
        </>
      )}
    </>
  );
}
