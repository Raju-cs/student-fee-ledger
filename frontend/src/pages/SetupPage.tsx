import { useState } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  CardHeader,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Grid2 as Grid,
  IconButton,
  InputAdornment,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableRow,
  TextField,
  Typography,
} from '@mui/material';
import AddIcon from '@mui/icons-material/Add';
import DeleteIcon from '@mui/icons-material/DeleteOutline';
import EditIcon from '@mui/icons-material/EditOutlined';
import { queryKeys, useBranches, usePrograms } from '../hooks/queries';
import { api, ApiError } from '../services/api';
import { EmptyState, ErrorAlert, Loading, PageHeader } from '../components/common';
import { formatDateTime, taka } from '../utils/format';
import type { Course } from '../types/api';

function BranchSection() {
  const queryClient = useQueryClient();
  const { data: branches, isLoading, error } = useBranches();
  const [name, setName] = useState('');
  const [code, setCode] = useState('');

  const create = useMutation({
    mutationFn: () => api.createBranch({ name: name.trim(), code: code.trim() || undefined }),
    onSuccess: () => {
      setName('');
      setCode('');
      queryClient.invalidateQueries({ queryKey: queryKeys.branches });
      queryClient.invalidateQueries({ queryKey: queryKeys.dashboard });
    },
  });
  const fe = (f: string) => (create.error instanceof ApiError ? create.error.field(f) : undefined);

  return (
    <Card variant="outlined">
      <CardHeader title="Branches" titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }} />
      <CardContent sx={{ pt: 0 }}>
        <Stack
          component="form"
          direction={{ xs: 'column', sm: 'row' }}
          gap={1.5}
          mb={2}
          onSubmit={(e) => {
            e.preventDefault();
            if (name.trim() && !create.isPending) create.mutate();
          }}
        >
          <TextField size="small" label="Branch name" value={name} onChange={(e) => setName(e.target.value)} error={!!fe('name')} helperText={fe('name')} fullWidth />
          <TextField
            size="small"
            label="Code"
            value={code}
            onChange={(e) => setCode(e.target.value.replace(/\D/g, '').slice(0, 2))}
            error={!!fe('code')}
            helperText={fe('code') ?? 'Optional'}
            sx={{ width: { sm: 110 }, flexShrink: 0 }}
          />
          <Button type="submit" variant="contained" disabled={!name.trim() || create.isPending} sx={{ alignSelf: { sm: 'flex-start' }, height: 40 }}>
            {create.isPending ? 'Adding…' : 'Add'}
          </Button>
        </Stack>
        {create.error && !fe('name') && !fe('code') && <ErrorAlert error={create.error} />}
        <Typography variant="caption" color="text.secondary" display="block" mb={1}>
          The 2-digit code prefixes every receipt number from that branch (e.g. 0100000001).
        </Typography>
        {isLoading ? (
          <Loading />
        ) : error ? (
          <ErrorAlert error={error} />
        ) : !branches?.length ? (
          <EmptyState>No branches yet.</EmptyState>
        ) : (
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>Code</TableCell>
                <TableCell>Name</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {branches.map((b) => (
                <TableRow key={b.id}>
                  <TableCell sx={{ fontFamily: 'monospace' }}>{b.code}</TableCell>
                  <TableCell>{b.name}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </CardContent>
    </Card>
  );
}

interface CourseRow {
  name: string;
  fee: string;
}

function ProgramForm() {
  const queryClient = useQueryClient();
  const [name, setName] = useState('');
  const [rows, setRows] = useState<CourseRow[]>([{ name: '', fee: '' }]);

  const valid = name.trim() && rows.length > 0 && rows.every((r) => r.name.trim() && /^\d+$/.test(r.fee) && Number(r.fee) > 0);

  const create = useMutation({
    mutationFn: () => api.createProgram({ name: name.trim(), courses: rows.map((r) => ({ name: r.name.trim(), fee: Number(r.fee) })) }),
    onSuccess: () => {
      setName('');
      setRows([{ name: '', fee: '' }]);
      queryClient.invalidateQueries({ queryKey: queryKeys.programs });
      queryClient.invalidateQueries({ queryKey: queryKeys.dashboard });
    },
  });

  const update = (i: number, patch: Partial<CourseRow>) => setRows((prev) => prev.map((r, idx) => (idx === i ? { ...r, ...patch } : r)));

  return (
    <Card variant="outlined">
      <CardHeader title="New program" titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }} />
      <CardContent sx={{ pt: 0 }}>
        <Box
          component="form"
          onSubmit={(e) => {
            e.preventDefault();
            if (valid && !create.isPending) create.mutate();
          }}
        >
          <TextField size="small" fullWidth label="Program name" value={name} onChange={(e) => setName(e.target.value)} sx={{ mb: 2 }} />
          <Typography variant="body2" fontWeight={600} mb={1}>
            Courses
          </Typography>
          <Stack gap={1.5} mb={1.5}>
            {rows.map((r, i) => (
              <Stack key={i} direction="row" gap={1} alignItems="center">
                <TextField size="small" label="Course name" value={r.name} onChange={(e) => update(i, { name: e.target.value })} fullWidth />
                <TextField
                  size="small"
                  label="Fee"
                  value={r.fee}
                  onChange={(e) => update(i, { fee: e.target.value.replace(/\D/g, '') })}
                  sx={{ width: 150, flexShrink: 0 }}
                  slotProps={{ input: { startAdornment: <InputAdornment position="start">৳</InputAdornment> }, htmlInput: { inputMode: 'numeric' } }}
                />
                <IconButton aria-label="Remove course" onClick={() => setRows((p) => p.filter((_, idx) => idx !== i))} disabled={rows.length === 1}>
                  <DeleteIcon />
                </IconButton>
              </Stack>
            ))}
          </Stack>
          <Button startIcon={<AddIcon />} onClick={() => setRows((p) => [...p, { name: '', fee: '' }])} sx={{ mb: 2 }}>
            Add course
          </Button>
          {create.error && <ErrorAlert error={create.error} title="Program not created" />}
          {create.isSuccess && <Alert severity="success" sx={{ mb: 2 }}>Program created.</Alert>}
          <Button type="submit" variant="contained" fullWidth disabled={!valid || create.isPending}>
            {create.isPending ? 'Creating…' : 'Create program'}
          </Button>
        </Box>
      </CardContent>
    </Card>
  );
}

function EditFeeDialog({ course, onClose }: { course: Course; onClose: () => void }) {
  const queryClient = useQueryClient();
  const [fee, setFee] = useState(String(course.fee));
  const valid = /^\d+$/.test(fee) && Number(fee) > 0;
  const save = useMutation({
    mutationFn: () => api.updateCourseFee(course.id, Number(fee)),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: queryKeys.programs });
      onClose();
    },
  });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs">
      <form
        onSubmit={(e) => {
          e.preventDefault();
          if (valid && !save.isPending) save.mutate();
        }}
      >
        <DialogTitle>Update fee · {course.name}</DialogTitle>
        <DialogContent>
          <DialogContentText mb={2}>
            Applies to new admissions only. Students already admitted keep the fee they were admitted with.
          </DialogContentText>
          <TextField
            autoFocus
            fullWidth
            label="New fee"
            value={fee}
            onChange={(e) => setFee(e.target.value.replace(/\D/g, ''))}
            slotProps={{ input: { startAdornment: <InputAdornment position="start">৳</InputAdornment> }, htmlInput: { inputMode: 'numeric' } }}
          />
          {save.error && <ErrorAlert error={save.error} />}
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>Cancel</Button>
          <Button type="submit" variant="contained" disabled={!valid || save.isPending}>
            {save.isPending ? 'Saving…' : 'Save'}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}

function ProgramList() {
  const { data: programs, isLoading, error, refetch } = usePrograms();
  const [editing, setEditing] = useState<Course | null>(null);

  if (isLoading) return <Loading />;
  if (error) return <ErrorAlert error={error} onRetry={() => refetch()} />;
  if (!programs?.length) return <EmptyState>No programs yet.</EmptyState>;

  return (
    <Stack gap={2}>
      {programs.map((p) => (
        <Card key={p.id} variant="outlined">
          <CardHeader
            title={p.name}
            subheader={`${p.courses.length} course(s) · total ${taka(p.courses.reduce((s, c) => s + c.fee, 0))}`}
            titleTypographyProps={{ variant: 'subtitle1', fontWeight: 600 }}
          />
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell>Course</TableCell>
                <TableCell align="right">Current fee</TableCell>
                <TableCell>Last changed</TableCell>
                <TableCell align="right" />
              </TableRow>
            </TableHead>
            <TableBody>
              {p.courses.map((c) => (
                <TableRow key={c.id}>
                  <TableCell>{c.name}</TableCell>
                  <TableCell align="right">{taka(c.fee)}</TableCell>
                  <TableCell>
                    <Typography variant="caption" color="text.secondary">
                      {formatDateTime(c.updatedAt)}
                    </Typography>
                  </TableCell>
                  <TableCell align="right">
                    <IconButton size="small" aria-label={`Edit fee for ${c.name}`} onClick={() => setEditing(c)}>
                      <EditIcon fontSize="small" />
                    </IconButton>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </Card>
      ))}
      {editing && <EditFeeDialog course={editing} onClose={() => setEditing(null)} />}
    </Stack>
  );
}

export default function SetupPage() {
  return (
    <>
      <PageHeader title="Setup" subtitle="Branches, programs, courses and current fees." />
      <Grid container spacing={3}>
        <Grid size={{ xs: 12, md: 5 }}>
          <Stack gap={3}>
            <BranchSection />
            <ProgramForm />
          </Stack>
        </Grid>
        <Grid size={{ xs: 12, md: 7 }}>
          <Typography variant="subtitle1" fontWeight={600} mb={1.5}>
            Programs and current fees
          </Typography>
          <ProgramList />
        </Grid>
      </Grid>
    </>
  );
}
