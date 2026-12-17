import { useEffect, useState } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import {
  Alert,
  Button,
  Card,
  CardHeader,
  Chip,
  Grid2 as Grid,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TextField,
} from '@mui/material';
import { useDailyCollection } from '../hooks/queries';
import { useBranch } from '../hooks/useBranch';
import { EmptyState, ErrorAlert, Loading, PageHeader, StatCard } from '../components/common';
import { formatBusinessDate, formatDateTime, taka, todayInDhaka } from '../utils/format';

export default function CollectionsPage() {
  const { branches, selectedBranch } = useBranch();
  const [branchId, setBranchId] = useState<number | ''>(selectedBranch?.id ?? '');
  const [date, setDate] = useState(todayInDhaka);

  useEffect(() => {
    if (branchId === '' && selectedBranch) setBranchId(selectedBranch.id);
  }, [branchId, selectedBranch]);

  const { data, isLoading, error, refetch, isFetching } = useDailyCollection(branchId || undefined, date);

  return (
    <>
      <PageHeader
        title="Daily collection"
        subtitle="Payments count on the day the money was received; reversals count on the day they were made, under the original branch. Days follow Bangladesh time."
      />
      <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} mb={3}>
        <TextField select size="small" label="Branch" value={branchId} onChange={(e) => setBranchId(Number(e.target.value))} sx={{ minWidth: 220 }}>
          {branches.map((b) => (
            <MenuItem key={b.id} value={b.id}>
              {b.code} · {b.name}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          size="small"
          type="date"
          label="Date"
          value={date}
          onChange={(e) => setDate(e.target.value)}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: todayInDhaka() } }}
        />
        <Stack direction="row" gap={1}>
          <Button onClick={() => setDate(todayInDhaka())}>Today</Button>
          <Button onClick={() => refetch()} disabled={isFetching}>
            Refresh
          </Button>
        </Stack>
      </Stack>

      {!branchId ? (
        <Alert severity="info">Select a branch.</Alert>
      ) : isLoading ? (
        <Loading />
      ) : error || !data ? (
        <ErrorAlert error={error} onRetry={() => refetch()} title="Could not load the report" />
      ) : (
        <>
          <Grid container spacing={2} mb={3}>
            <Grid size={{ xs: 12, sm: 4 }}>
              <StatCard label="Payments received" value={taka(data.paymentsTotal)} hint={`${data.paymentCount} payment(s)`} />
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              <StatCard label="Reversals" value={taka(data.reversalsTotal)} hint={`${data.reversalCount} reversal(s)`} tone={data.reversalsTotal ? 'error' : undefined} />
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              <StatCard
                label="Net movement"
                value={taka(data.netCollection)}
                hint={`${data.branchName} · ${formatBusinessDate(data.date)}`}
                tone={data.netCollection < 0 ? 'error' : 'success'}
              />
            </Grid>
          </Grid>

          <Card variant="outlined" sx={{ mb: 3 }}>
            <CardHeader title="Payments received" titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }} />
            {data.payments.length === 0 ? (
              <EmptyState>No payments received on this day.</EmptyState>
            ) : (
              <TableContainer>
                <Table size="small">
                  <TableHead>
                    <TableRow>
                      <TableCell>Time</TableCell>
                      <TableCell>Receipt</TableCell>
                      <TableCell>Student</TableCell>
                      <TableCell align="right">Amount</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {data.payments.map((p) => (
                      <TableRow key={p.paymentId}>
                        <TableCell>{formatDateTime(p.receivedAt)}</TableCell>
                        <TableCell>
                          <Button size="small" component={RouterLink} to={`/receipts/${p.paymentId}`} sx={{ fontFamily: 'monospace', px: 0.5 }}>
                            {p.receiptNumber}
                          </Button>
                          {p.reversedLater && p.reversedAt && (
                            <Chip size="small" variant="outlined" color="error" sx={{ ml: 1 }} label={`Reversed ${formatDateTime(p.reversedAt)}`} />
                          )}
                        </TableCell>
                        <TableCell>
                          <Button size="small" component={RouterLink} to={`/students/${p.studentId}`} sx={{ px: 0.5 }}>
                            {p.studentName}
                          </Button>
                        </TableCell>
                        <TableCell align="right">{taka(p.amount)}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableContainer>
            )}
          </Card>

          <Card variant="outlined">
            <CardHeader title="Reversals made" titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }} />
            {data.reversals.length === 0 ? (
              <EmptyState>No reversals on this day.</EmptyState>
            ) : (
              <TableContainer>
                <Table size="small">
                  <TableHead>
                    <TableRow>
                      <TableCell>Reversed at</TableCell>
                      <TableCell>Original receipt</TableCell>
                      <TableCell>Student</TableCell>
                      <TableCell>Reason</TableCell>
                      <TableCell align="right">Amount</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {data.reversals.map((r) => (
                      <TableRow key={r.reversalId}>
                        <TableCell>{formatDateTime(r.reversedAt)}</TableCell>
                        <TableCell>
                          <Button size="small" component={RouterLink} to={`/receipts/${r.paymentId}`} sx={{ fontFamily: 'monospace', px: 0.5 }}>
                            {r.receiptNumber}
                          </Button>
                          <div style={{ fontSize: 12, color: '#666' }}>received {formatDateTime(r.originalReceivedAt)}</div>
                        </TableCell>
                        <TableCell>{r.studentName}</TableCell>
                        <TableCell>{r.reason}</TableCell>
                        <TableCell align="right">−{taka(r.amount)}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableContainer>
            )}
          </Card>
        </>
      )}
    </>
  );
}
