import { useEffect, useState } from 'react';
import { Link as RouterLink, useNavigate, useSearchParams } from 'react-router-dom';
import {
  Button,
  Card,
  Chip,
  InputAdornment,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TablePagination,
  TableRow,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import SearchIcon from '@mui/icons-material/Search';
import { useStudents } from '../hooks/queries';
import { EmptyState, ErrorAlert, Loading, PageHeader } from '../components/common';
import { taka } from '../utils/format';

type DueFilter = 'all' | 'due' | 'paid';

export default function StudentsPage() {
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const [searchInput, setSearchInput] = useState(params.get('search') ?? '');
  const search = params.get('search') ?? '';
  const filter = (params.get('filter') as DueFilter) || 'all';
  const page = Number(params.get('page') ?? '1');
  const [pageSize, setPageSize] = useState(20);

  // Debounce typing into the URL (keeps search shareable and back-button friendly).
  useEffect(() => {
    const t = setTimeout(() => {
      if (searchInput.trim() !== search) {
        const next = new URLSearchParams(params);
        if (searchInput.trim()) next.set('search', searchInput.trim());
        else next.delete('search');
        next.delete('page');
        setParams(next, { replace: true });
      }
    }, 300);
    return () => clearTimeout(t);
  }, [searchInput, search, params, setParams]);

  const { data, isLoading, isFetching, error, refetch } = useStudents({
    search: search || undefined,
    hasDue: filter === 'all' ? undefined : filter === 'due',
    page,
    pageSize,
  });

  const setParam = (key: string, value: string | null) => {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value);
    else next.delete(key);
    if (key !== 'page') next.delete('page');
    setParams(next);
  };

  return (
    <>
      <PageHeader
        title="Students"
        subtitle="Search by name or mobile number. Select a student to view the ledger or receive a payment."
        action={
          <Button variant="contained" component={RouterLink} to="/admission">
            New admission
          </Button>
        }
      />

      <Stack direction={{ xs: 'column', sm: 'row' }} gap={2} mb={2}>
        <TextField
          fullWidth
          size="small"
          placeholder="Search name or mobile (e.g. Rahim or 01712)"
          value={searchInput}
          onChange={(e) => setSearchInput(e.target.value)}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <SearchIcon />
                </InputAdornment>
              ),
            },
          }}
        />
        <ToggleButtonGroup
          size="small"
          exclusive
          value={filter}
          onChange={(_, v: DueFilter | null) => v && setParam('filter', v === 'all' ? null : v)}
        >
          <ToggleButton value="all">All</ToggleButton>
          <ToggleButton value="due">Has due</ToggleButton>
          <ToggleButton value="paid">Fully paid</ToggleButton>
        </ToggleButtonGroup>
      </Stack>

      <ErrorAlert error={error} onRetry={() => refetch()} title="Could not load students" />

      <Card variant="outlined" sx={{ opacity: isFetching && !isLoading ? 0.7 : 1 }}>
        {isLoading ? (
          <Loading />
        ) : !data || data.items.length === 0 ? (
          <EmptyState>{search ? `No students match "${search}".` : 'No students yet. Start with a new admission.'}</EmptyState>
        ) : (
          <>
            <TableContainer>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>Student</TableCell>
                    <TableCell>Program</TableCell>
                    <TableCell align="right">Payable</TableCell>
                    <TableCell align="right">Paid</TableCell>
                    <TableCell align="right">Due</TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {data.items.map((s) => (
                    <TableRow
                      key={s.id}
                      hover
                      sx={{ cursor: 'pointer' }}
                      onClick={() => navigate(`/students/${s.id}`)}
                      tabIndex={0}
                      onKeyDown={(e) => e.key === 'Enter' && navigate(`/students/${s.id}`)}
                    >
                      <TableCell>
                        <Typography fontWeight={500}>{s.name}</Typography>
                        <Typography variant="caption" color="text.secondary">
                          #{s.id} · {s.mobile}
                        </Typography>
                      </TableCell>
                      <TableCell>
                        {s.programName}
                        <Typography variant="caption" color="text.secondary" display="block">
                          Admitted at {s.admissionBranchName}
                        </Typography>
                      </TableCell>
                      <TableCell align="right">{taka(s.netPayable)}</TableCell>
                      <TableCell align="right">{taka(s.totalPaid)}</TableCell>
                      <TableCell align="right">
                        {s.due > 0 ? <Chip size="small" color="warning" label={taka(s.due)} /> : <Chip size="small" color="success" label="Paid" />}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableContainer>
            <TablePagination
              component="div"
              count={data.totalCount}
              page={page - 1}
              rowsPerPage={pageSize}
              rowsPerPageOptions={[10, 20, 50, 100]}
              onPageChange={(_, p) => setParam('page', String(p + 1))}
              onRowsPerPageChange={(e) => {
                setPageSize(Number(e.target.value));
                setParam('page', null);
              }}
            />
          </>
        )}
      </Card>
    </>
  );
}
