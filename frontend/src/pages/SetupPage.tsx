import { useEffect, useState } from 'react';
import {
  Alert,
  Button,
  Grid2 as Grid,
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
import { taka } from '../utils';
import type { Program } from '../types';

export default function SetupPage() {
  const { branches, reloadBranches } = useBranch();
  const [programs, setPrograms] = useState<Program[]>([]);

  // new branch
  const [branchName, setBranchName] = useState('');
  const [branchCode, setBranchCode] = useState('');
  const [branchError, setBranchError] = useState('');

  // new program
  const [programName, setProgramName] = useState('');
  const [courses, setCourses] = useState([{ name: '', fee: '' }]);
  const [programError, setProgramError] = useState('');

  const loadPrograms = () => {
    api.get<Program[]>('/programs').then(setPrograms).catch((err) => setProgramError(errorText(err)));
  };

  useEffect(loadPrograms, []);

  async function addBranch(e: React.FormEvent) {
    e.preventDefault();
    setBranchError('');
    try {
      await api.post('/branches', { name: branchName, code: branchCode || undefined });
      setBranchName('');
      setBranchCode('');
      reloadBranches();
    } catch (err) {
      setBranchError(errorText(err));
    }
  }

  async function addProgram(e: React.FormEvent) {
    e.preventDefault();
    setProgramError('');
    try {
      await api.post('/programs', {
        name: programName,
        courses: courses.map((c) => ({ name: c.name, fee: Number(c.fee) })),
      });
      setProgramName('');
      setCourses([{ name: '', fee: '' }]);
      loadPrograms();
    } catch (err) {
      setProgramError(errorText(err));
    }
  }

  function updateCourse(index: number, field: 'name' | 'fee', value: string) {
    const copy = [...courses];
    copy[index] = { ...copy[index], [field]: value };
    setCourses(copy);
  }

  async function changeFee(courseId: number, currentFee: number) {
    const value = prompt('New fee (only new admissions will use it):', String(currentFee));
    if (!value) return;
    try {
      await api.patch(`/courses/${courseId}`, { fee: Number(value) });
      loadPrograms();
    } catch (err) {
      alert(errorText(err));
    }
  }

  return (
    <>
      <Typography variant="h5" mb={2}>
        Setup
      </Typography>

      <Grid container spacing={3}>
        <Grid size={{ xs: 12, md: 5 }}>
          <Paper sx={{ p: 2, mb: 3 }}>
            <Typography variant="h6" mb={2}>
              Branches
            </Typography>
            <form onSubmit={addBranch}>
              <Stack direction="row" gap={1} mb={1}>
                <TextField size="small" label="Name" value={branchName} onChange={(e) => setBranchName(e.target.value)} required fullWidth />
                <TextField
                  size="small"
                  label="Code"
                  placeholder="04"
                  value={branchCode}
                  onChange={(e) => setBranchCode(e.target.value)}
                  sx={{ width: 110, flexShrink: 0 }}
                />
                <Button type="submit" variant="contained">
                  Add
                </Button>
              </Stack>
            </form>
            <Typography variant="caption" color="text.secondary">
              Code is 2 digits and used at the start of receipt numbers. Leave empty to auto assign.
            </Typography>
            {branchError && <Alert severity="error" sx={{ mt: 1 }}>{branchError}</Alert>}
            <Table size="small" sx={{ mt: 1 }}>
              <TableBody>
                {branches.map((b) => (
                  <TableRow key={b.id}>
                    <TableCell width={60}>{b.code}</TableCell>
                    <TableCell>{b.name}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </Paper>

          <Paper sx={{ p: 2 }}>
            <Typography variant="h6" mb={2}>
              New Program
            </Typography>
            <form onSubmit={addProgram}>
              <Stack gap={1.5}>
                <TextField size="small" label="Program name" value={programName} onChange={(e) => setProgramName(e.target.value)} required />
                {courses.map((c, i) => (
                  <Stack direction="row" gap={1} key={i}>
                    <TextField size="small" label="Course" value={c.name} onChange={(e) => updateCourse(i, 'name', e.target.value)} required fullWidth />
                    <TextField
                      size="small"
                      label="Fee"
                      type="number"
                      value={c.fee}
                      onChange={(e) => updateCourse(i, 'fee', e.target.value)}
                      required
                      sx={{ width: 120 }}
                    />
                    {courses.length > 1 && (
                      <Button color="error" onClick={() => setCourses(courses.filter((_, idx) => idx !== i))}>
                        X
                      </Button>
                    )}
                  </Stack>
                ))}
                <Button onClick={() => setCourses([...courses, { name: '', fee: '' }])}>+ Add course</Button>
                {programError && <Alert severity="error">{programError}</Alert>}
                <Button type="submit" variant="contained">
                  Save Program
                </Button>
              </Stack>
            </form>
          </Paper>
        </Grid>

        <Grid size={{ xs: 12, md: 7 }}>
          <Typography variant="h6" mb={1}>
            Programs
          </Typography>
          {programs.map((p) => (
            <Paper key={p.id} sx={{ mb: 2 }}>
              <Typography sx={{ p: 1.5, fontWeight: 'bold' }}>{p.name}</Typography>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell>Course</TableCell>
                    <TableCell align="right">Current Fee</TableCell>
                    <TableCell />
                  </TableRow>
                </TableHead>
                <TableBody>
                  {p.courses.map((c) => (
                    <TableRow key={c.id}>
                      <TableCell>{c.name}</TableCell>
                      <TableCell align="right">{taka(c.fee)}</TableCell>
                      <TableCell align="right">
                        <Button size="small" onClick={() => changeFee(c.id, c.fee)}>
                          Change fee
                        </Button>
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </Paper>
          ))}
        </Grid>
      </Grid>
    </>
  );
}
