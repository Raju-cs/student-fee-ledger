import { Link as RouterLink } from 'react-router-dom';
import { Button, Card, CardHeader, Grid2 as Grid, Table, TableBody, TableCell, TableContainer, TableHead, TableRow } from '@mui/material';
import { useDashboard } from '../hooks/queries';
import { useBranch } from '../hooks/useBranch';
import { EmptyState, ErrorAlert, Loading, PageHeader, StatCard } from '../components/common';
import { formatBusinessDate, taka } from '../utils/format';

export default function DashboardPage() {
  const { data, isLoading, error, refetch } = useDashboard();
  const { selectedBranch } = useBranch();

  if (isLoading) return <Loading />;
  if (error || !data) return <ErrorAlert error={error} onRetry={() => refetch()} title="Could not load the dashboard" />;

  const mine = data.branches.find((b) => b.branchId === selectedBranch?.id);

  return (
    <>
      <PageHeader
        title="Dashboard"
        subtitle={`Today is ${formatBusinessDate(data.today)} (Bangladesh time)`}
        action={
          <Button variant="contained" component={RouterLink} to="/admission">
            New admission
          </Button>
        }
      />
      <Grid container spacing={2} mb={3}>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}>
          <StatCard label="Students" value={data.studentCount.toLocaleString('en-IN')} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}>
          <StatCard label="Total payable" value={taka(data.totalPayable)} hint="After discounts, all branches" />
        </Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}>
          <StatCard label="Collected" value={taka(data.totalCollected)} hint="Net of reversals" tone="success" />
        </Grid>
        <Grid size={{ xs: 12, sm: 6, md: 3 }}>
          <StatCard label="Outstanding due" value={taka(data.outstandingDue)} tone={data.outstandingDue > 0 ? 'warning' : undefined} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <StatCard
            label="Today's net collection · all branches"
            value={taka(data.todayNet)}
            hint={`Received ${taka(data.todayReceived)} · Reversed ${taka(data.todayReversed)}`}
          />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <StatCard
            label={`Today's net collection · ${selectedBranch?.name ?? 'selected branch'}`}
            value={taka(mine?.net ?? 0)}
            hint={`Received ${taka(mine?.received ?? 0)} · Reversed ${taka(mine?.reversed ?? 0)}`}
          />
        </Grid>
      </Grid>

      <Grid container spacing={2}>
        <Grid size={{ xs: 12, md: 6 }}>
          <Card variant="outlined">
            <CardHeader title="Today by branch" titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }} />
            {data.branches.length === 0 ? (
              <EmptyState>No branches yet.</EmptyState>
            ) : (
              <TableContainer>
                <Table size="small">
                  <TableHead>
                    <TableRow>
                      <TableCell>Branch</TableCell>
                      <TableCell align="right">Received</TableCell>
                      <TableCell align="right">Reversed</TableCell>
                      <TableCell align="right">Net</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {data.branches.map((b) => (
                      <TableRow key={b.branchId} selected={b.branchId === selectedBranch?.id}>
                        <TableCell>
                          {b.branchCode} · {b.branchName}
                        </TableCell>
                        <TableCell align="right">{taka(b.received)}</TableCell>
                        <TableCell align="right">{taka(b.reversed)}</TableCell>
                        <TableCell align="right">{taka(b.net)}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableContainer>
            )}
          </Card>
        </Grid>
        <Grid size={{ xs: 12, md: 6 }}>
          <Card variant="outlined">
            <CardHeader title="Due by program" titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }} />
            {data.programs.length === 0 ? (
              <EmptyState>No programs yet.</EmptyState>
            ) : (
              <TableContainer>
                <Table size="small">
                  <TableHead>
                    <TableRow>
                      <TableCell>Program</TableCell>
                      <TableCell align="right">Students</TableCell>
                      <TableCell align="right">Paid</TableCell>
                      <TableCell align="right">Due</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {data.programs.map((p) => (
                      <TableRow key={p.programId}>
                        <TableCell>{p.programName}</TableCell>
                        <TableCell align="right">{p.studentCount}</TableCell>
                        <TableCell align="right">{taka(p.totalPaid)}</TableCell>
                        <TableCell align="right">{taka(p.due)}</TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </TableContainer>
            )}
          </Card>
        </Grid>
      </Grid>
    </>
  );
}
