import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import {
  Alert, Button, MenuItem, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography,
} from '@mui/material';
import { api, errorText } from '../api';
import { useBranch } from '../BranchContext';
import { taka } from '../utils';
import type { StudentListItem } from '../types';

export default function StudentsPage() {
  const navigate = useNavigate();
  const { branches } = useBranch();
  const [search, setSearch] = useState('');
  // 0 = all branches
  const [branchId, setBranchId] = useState(0);
  const [students, setStudents] = useState<StudentListItem[]>([]);
  const [error, setError] = useState('');

  useEffect(() => {
    // wait a little after typing before calling the API
    const timer = setTimeout(() => {
      const params = new URLSearchParams({ pageSize: '100', search: search.trim() });
      if (branchId) params.set('branchId', String(branchId));
      api
        .get<{ items: StudentListItem[] }>(`/students?${params}`)
        .then((res) => {
          setStudents(res.items);
          setError('');
        })
        .catch((err) => setError(errorText(err)));
    }, 300);
    return () => clearTimeout(timer);
  }, [search, branchId]);

  return (
    <>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={2}>
        <Typography variant="h5">Students</Typography>
        <Button variant="contained" component={Link} to="/admission">
          New Admission
        </Button>
      </Stack>

      <Stack direction="row" spacing={2} mb={2}>
        <TextField
          size="small"
          label="Search by name or mobile"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
          sx={{ width: 320 }}
        />
        <TextField
          select
          size="small"
          label="Branch"
          value={branchId}
          onChange={(e) => setBranchId(Number(e.target.value))}
          sx={{ width: 220 }}
        >
          <MenuItem value={0}>All Branches</MenuItem>
          {branches.map((b) => (
            <MenuItem key={b.id} value={b.id}>
              {b.code} - {b.name}
            </MenuItem>
          ))}
        </TextField>
      </Stack>

      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      <Paper>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>ID</TableCell>
              <TableCell>Name</TableCell>
              <TableCell>Mobile</TableCell>
              <TableCell>Branch</TableCell>
              <TableCell>Program</TableCell>
              <TableCell align="right">Payable</TableCell>
              <TableCell align="right">Paid</TableCell>
              <TableCell align="right">Due</TableCell>
            </TableRow>
          </TableHead>
          <TableBody>
            {students.map((s) => (
              <TableRow key={s.id} hover sx={{ cursor: 'pointer' }} onClick={() => navigate(`/students/${s.id}`)}>
                <TableCell>{s.id}</TableCell>
                <TableCell>{s.name}</TableCell>
                <TableCell>{s.mobile}</TableCell>
                <TableCell>{s.admissionBranchName}</TableCell>
                <TableCell>{s.programName}</TableCell>
                <TableCell align="right">{taka(s.netPayable)}</TableCell>
                <TableCell align="right">{taka(s.totalPaid)}</TableCell>
                <TableCell align="right">{taka(s.due)}</TableCell>
              </TableRow>
            ))}
            {students.length === 0 && (
              <TableRow>
                <TableCell colSpan={8} align="center">
                  No students found
                </TableCell>
              </TableRow>
            )}
          </TableBody>
        </Table>
      </Paper>
    </>
  );
}
