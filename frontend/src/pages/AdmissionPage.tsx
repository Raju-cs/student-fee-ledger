import { useEffect, useMemo, useState } from 'react';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Checkbox,
  FormControl,
  FormControlLabel,
  FormGroup,
  FormHelperText,
  FormLabel,
  Grid2 as Grid,
  InputAdornment,
  MenuItem,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableFooter,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import { usePrograms, queryKeys } from '../hooks/queries';
import { useBranch } from '../hooks/useBranch';
import { api, ApiError } from '../services/api';
import { EmptyState, ErrorAlert, Loading, PageHeader } from '../components/common';
import { taka } from '../utils/format';

function useDebounced<T>(value: T, ms: number): T {
  const [v, setV] = useState(value);
  useEffect(() => {
    const t = setTimeout(() => setV(value), ms);
    return () => clearTimeout(t);
  }, [value, ms]);
  return v;
}

const DISCOUNT_PATTERN = /^(100(\.0{1,2})?|\d{1,2}(\.\d{1,2})?)$/;

export default function AdmissionPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { selectedBranch } = useBranch();
  const { data: programs, isLoading, error: programsError, refetch } = usePrograms();

  const [name, setName] = useState('');
  const [mobile, setMobile] = useState('');
  const [programId, setProgramId] = useState<number | ''>('');
  const [courseIds, setCourseIds] = useState<number[]>([]);
  const [discount, setDiscount] = useState('0');

  const program = programs?.find((p) => p.id === programId);
  const discountValid = DISCOUNT_PATTERN.test(discount.trim());
  const discountValue = discountValid ? Number(discount) : 0;

  // The backend is the only place fees are calculated; the screen shows its quote.
  const quoteInput = useDebounced(
    useMemo(() => ({ programId: programId || 0, courseIds, discountPercent: discountValue }), [programId, courseIds, discountValue]),
    250,
  );
  const quote = useQuery({
    queryKey: ['quote', quoteInput],
    queryFn: () => api.quoteAdmission(quoteInput),
    enabled: quoteInput.programId > 0 && quoteInput.courseIds.length > 0 && discountValid,
    retry: false,
  });

  const admit = useMutation({
    mutationFn: () =>
      api.admitStudent({
        name: name.trim(),
        mobile: mobile.trim(),
        branchId: selectedBranch!.id,
        programId: programId as number,
        courseIds,
        discountPercent: discountValue,
        expectedNetPayable: quote.data?.netPayable,
      }),
    onSuccess: (student) => {
      queryClient.invalidateQueries({ queryKey: queryKeys.studentsAll });
      queryClient.invalidateQueries({ queryKey: queryKeys.dashboard });
      navigate(`/students/${student.id}`, { state: { admitted: true } });
    },
    onError: (e) => {
      if (e instanceof ApiError && e.code === 'fees_changed') {
        queryClient.invalidateQueries({ queryKey: queryKeys.programs });
        quote.refetch();
      }
    },
  });

  const fieldError = (f: string) => (admit.error instanceof ApiError ? admit.error.field(f) : undefined);

  const toggleCourse = (id: number) =>
    setCourseIds((prev) => (prev.includes(id) ? prev.filter((c) => c !== id) : [...prev, id]));

  const canSubmit =
    !!selectedBranch && name.trim() && mobile.trim() && programId && courseIds.length > 0 && discountValid && quote.isSuccess && !admit.isPending;

  if (isLoading) return <Loading />;
  if (programsError) return <ErrorAlert error={programsError} onRetry={() => refetch()} title="Could not load programs" />;

  if (!programs || programs.length === 0) {
    return (
      <>
        <PageHeader title="New admission" />
        <EmptyState>
          No programs exist yet.{' '}
          <Button component={RouterLink} to="/setup">
            Create one in Setup
          </Button>
        </EmptyState>
      </>
    );
  }

  return (
    <>
      <PageHeader
        title="New admission"
        subtitle={selectedBranch ? `Admitting at ${selectedBranch.code} · ${selectedBranch.name}` : 'Select a working branch in the header first.'}
      />

      <Grid container spacing={3}>
        <Grid size={{ xs: 12, md: 6 }}>
          <Card variant="outlined">
            <CardContent
              component="form"
              noValidate
              onSubmit={(e) => {
                e.preventDefault();
                if (canSubmit) admit.mutate();
              }}
            >
              <Stack gap={2.5}>
                <TextField
                  label="Student name"
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                  required
                  autoFocus
                  error={!!fieldError('name')}
                  helperText={fieldError('name')}
                  slotProps={{ htmlInput: { maxLength: 100 } }}
                />
                <TextField
                  label="Mobile number"
                  value={mobile}
                  onChange={(e) => setMobile(e.target.value)}
                  required
                  placeholder="01712345678"
                  error={!!fieldError('mobile')}
                  helperText={fieldError('mobile') ?? 'Bangladeshi mobile, 11 digits (+880 accepted)'}
                  slotProps={{ htmlInput: { inputMode: 'tel' } }}
                />
                <TextField
                  select
                  label="Program"
                  value={programId}
                  onChange={(e) => {
                    setProgramId(Number(e.target.value));
                    setCourseIds([]);
                  }}
                  required
                  error={!!fieldError('programId')}
                  helperText={fieldError('programId')}
                >
                  {programs.map((p) => (
                    <MenuItem key={p.id} value={p.id}>
                      {p.name}
                    </MenuItem>
                  ))}
                </TextField>

                {program && (
                  <FormControl error={!!fieldError('courseIds')} component="fieldset">
                    <FormLabel component="legend">Courses</FormLabel>
                    <FormGroup>
                      {program.courses.map((c) => (
                        <FormControlLabel
                          key={c.id}
                          control={<Checkbox checked={courseIds.includes(c.id)} onChange={() => toggleCourse(c.id)} />}
                          label={
                            <Stack direction="row" justifyContent="space-between" width="100%" gap={2}>
                              <span>{c.name}</span>
                              <Typography color="text.secondary">{taka(c.fee)}</Typography>
                            </Stack>
                          }
                          sx={{ mr: 0, '& .MuiFormControlLabel-label': { flexGrow: 1 } }}
                        />
                      ))}
                    </FormGroup>
                    {fieldError('courseIds') && <FormHelperText>{fieldError('courseIds')}</FormHelperText>}
                  </FormControl>
                )}

                <TextField
                  label="Discount"
                  value={discount}
                  onChange={(e) => setDiscount(e.target.value)}
                  error={!discountValid || !!fieldError('discountPercent')}
                  helperText={!discountValid ? 'Enter 0–100 with at most two decimals' : fieldError('discountPercent')}
                  slotProps={{
                    input: { endAdornment: <InputAdornment position="end">%</InputAdornment> },
                    htmlInput: { inputMode: 'decimal' },
                  }}
                />

                {admit.error && !(admit.error instanceof ApiError && Object.keys(admit.error.fieldErrors).length > 0) && (
                  <ErrorAlert error={admit.error} title={admit.error instanceof ApiError && admit.error.code === 'fees_changed' ? 'Fees changed' : 'Admission failed'} />
                )}

                <Button type="submit" variant="contained" size="large" disabled={!canSubmit}>
                  {admit.isPending ? 'Saving…' : quote.data ? `Admit student · payable ${taka(quote.data.netPayable)}` : 'Admit student'}
                </Button>
              </Stack>
            </CardContent>
          </Card>
        </Grid>

        <Grid size={{ xs: 12, md: 6 }}>
          <Card variant="outlined">
            <CardContent>
              <Typography variant="subtitle1" fontWeight={600} mb={1}>
                Fee breakdown
              </Typography>
              {courseIds.length === 0 ? (
                <EmptyState>Select a program and courses to see the fee.</EmptyState>
              ) : quote.isError ? (
                <ErrorAlert error={quote.error} />
              ) : !quote.data ? (
                <Loading label="Calculating…" />
              ) : (
                <Box sx={{ overflowX: 'auto', opacity: quote.isFetching ? 0.6 : 1 }}>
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
                      {quote.data.courses.map((l) => (
                        <TableRow key={l.courseId}>
                          <TableCell>{l.courseName}</TableCell>
                          <TableCell align="right">{taka(l.fee)}</TableCell>
                          <TableCell align="right">{taka(l.discountAmount)}</TableCell>
                          <TableCell align="right">{taka(l.netPayable)}</TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                    <TableFooter>
                      <TableRow>
                        <TableCell sx={{ fontWeight: 700, color: 'text.primary' }}>Total</TableCell>
                        <TableCell align="right" sx={{ fontWeight: 700, color: 'text.primary' }}>{taka(quote.data.totalFee)}</TableCell>
                        <TableCell align="right" sx={{ fontWeight: 700, color: 'text.primary' }}>
                          {taka(quote.data.totalDiscount)}
                        </TableCell>
                        <TableCell align="right" sx={{ fontWeight: 700, color: 'text.primary' }}>{taka(quote.data.netPayable)}</TableCell>
                      </TableRow>
                    </TableFooter>
                  </Table>
                  <Alert severity="info" sx={{ mt: 2 }}>
                    Discount {quote.data.discountPercent}% of {taka(quote.data.totalFee)} = {taka(quote.data.totalDiscount)} (rounded to whole
                    taka). These fees are locked in at admission; later fee changes won't affect this student.
                  </Alert>
                </Box>
              )}
            </CardContent>
          </Card>
        </Grid>
      </Grid>
    </>
  );
}
