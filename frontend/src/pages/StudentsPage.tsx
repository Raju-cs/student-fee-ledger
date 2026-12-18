import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { Alert, Button, Paper, Stack, Table, TableBody, TableCell, TableHead, TableRow, TextField, Typography } from '@mui/material';
import { api, errorText } from '../api';
import { taka } from '../utils';
import type { StudentListItem } from '../types';

export default function StudentsPage() {
  const navigate = useNavigate();
  const [search, setSearch] = useState('');
  const [students, setStudents] = useState<StudentListItem[]>([]);
  const [error, setError] = useState('');

  useEffect(() => {
    // wait a little after typing before calling the API
    const timer = setTimeout(() => {
      api
        .get<{ items: StudentListItem[] }>(`/students?pageSize=100&search=${encodeURIComponent(search.trim())}`)
        .then((res) => setStudents(res.items))
        .catch((err) => setError(errorText(err)));
    }, 300);
    return () => clearTimeout(timer);
  }, [search]);

  return (
    <>
      <Stack direction="row" justifyContent="space-between" alignItems="center" mb={2}>
        <Typography variant="h5">Students</Typography>
        <Button variant="contained" component={Link} to="/admission">
          New Admission
        </Button>
      </Stack>

      <TextField
        size="small"
        label="Search by name or mobile"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        sx={{ width: 320, mb: 2 }}
      />

      {error && <Alert severity="error" sx={{ mb: 2 }}>{error}</Alert>}

      <Paper>
        <Table size="small">
          <TableHead>
            <TableRow>
              <TableCell>ID</TableCell>
              <TableCell>Name</TableCell>
              <TableCell>Mobile</TableCell>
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
                <TableCell>{s.programName}</TableCell>
                <TableCell align="right">{taka(s.netPayable)}</TableCell>
                <TableCell align="right">{taka(s.totalPaid)}</TableCell>
                <TableCell align="right">{taka(s.due)}</TableCell>
              </TableRow>
            ))}
            {students.length === 0 && (
              <TableRow>
                <TableCell colSpan={7} align="center">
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
