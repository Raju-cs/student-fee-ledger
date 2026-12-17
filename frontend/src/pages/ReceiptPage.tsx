import { Link as RouterLink, useParams } from 'react-router-dom';
import { Alert, Box, Button, Card, CardContent, Divider, GlobalStyles, Stack, Typography } from '@mui/material';
import PrintIcon from '@mui/icons-material/PrintOutlined';
import { useReceipt } from '../hooks/queries';
import { ErrorAlert, Loading } from '../components/common';
import { formatDateTime, taka } from '../utils/format';

function Row({ label, value, strong }: { label: string; value: React.ReactNode; strong?: boolean }) {
  return (
    <Stack direction="row" justifyContent="space-between" py={0.75} gap={2}>
      <Typography color="text.secondary">{label}</Typography>
      <Typography fontWeight={strong ? 700 : 500} textAlign="right">
        {value}
      </Typography>
    </Stack>
  );
}

export default function ReceiptPage() {
  const id = Number(useParams().paymentId);
  const { data: r, isLoading, error, refetch } = useReceipt(id);

  if (isLoading) return <Loading />;
  if (error || !r) return <ErrorAlert error={error} onRetry={() => refetch()} title="Could not load the receipt" />;

  return (
    <Box maxWidth={520} mx="auto">
      {/* Print only the receipt card. */}
      <GlobalStyles
        styles={{
          '@media print': {
            'header, nav, .MuiDrawer-root, .no-print': { display: 'none !important' },
            main: { padding: '0 !important' },
            body: { background: '#fff !important' },
          },
        }}
      />
      <Stack direction="row" justifyContent="space-between" mb={2} className="no-print">
        <Button component={RouterLink} to={`/students/${r.studentId}`}>
          Back to student
        </Button>
        <Button variant="contained" startIcon={<PrintIcon />} onClick={() => window.print()}>
          Print
        </Button>
      </Stack>

      <Card variant="outlined">
        <CardContent sx={{ p: 3 }}>
          <Typography variant="overline" color="text.secondary">
            Money receipt
          </Typography>
          <Typography variant="h5" fontWeight={700} sx={{ fontFamily: 'monospace', letterSpacing: 1 }}>
            {r.receiptNumber}
          </Typography>
          <Typography color="text.secondary" mb={2}>
            {r.branchName} branch (code {r.branchCode})
          </Typography>

          {r.reversal && (
            <Alert severity="error" sx={{ mb: 2 }}>
              This payment was reversed on {formatDateTime(r.reversal.reversedAt)}. Reason: {r.reversal.reason}
            </Alert>
          )}

          <Divider sx={{ mb: 1 }} />
          <Row label="Student" value={`${r.studentName} (#${r.studentId})`} />
          <Row label="Mobile" value={r.studentMobile} />
          <Row label="Program" value={r.programName} />
          <Row label="Received at" value={formatDateTime(r.receivedAt)} />
          {r.recordedAt !== r.receivedAt && <Row label="Recorded at" value={formatDateTime(r.recordedAt)} />}
          <Divider sx={{ my: 1 }} />
          <Row label="Amount received" value={taka(r.amount)} strong />
          <Row label="Due after this payment" value={taka(r.dueAfterPayment)} />
          <Divider sx={{ my: 1 }} />
          <Typography variant="caption" color="text.secondary">
            Times are Bangladesh time (Asia/Dhaka). Payments are never edited; corrections appear as reversals.
          </Typography>
        </CardContent>
      </Card>
    </Box>
  );
}
