import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Alert, Button, Checkbox, FormControlLabel, MenuItem, Paper, Stack, TextField, Typography } from '@mui/material';
import { api, errorText } from '../api';
import { useBranch } from '../BranchContext';
import { taka } from '../utils';
import type { Program, Student } from '../types';

export default function AdmissionPage() {
  const navigate = useNavigate();
  const { branches } = useBranch();

  const [programs, setPrograms] = useState<Program[]>([]);
  const [branchId, setBranchId] = useState(0);
  const [name, setName] = useState('');
  const [mobile, setMobile] = useState('');
  const [programId, setProgramId] = useState(0);
  const [courseIds, setCourseIds] = useState<number[]>([]);
  const [discount, setDiscount] = useState('0');
  const [error, setError] = useState('');
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    api.get<Program[]>('/programs').then(setPrograms).catch((err) => setError(errorText(err)));
  }, []);

  const program = programs.find((p) => p.id === programId);
  // Only for display. The discount and payable amount are calculated by the backend.
  const totalFee = program?.courses.filter((c) => courseIds.includes(c.id)).reduce((sum, c) => sum + c.fee, 0) ?? 0;

  function toggleCourse(id: number) {
    setCourseIds(courseIds.includes(id) ? courseIds.filter((c) => c !== id) : [...courseIds, id]);
  }

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!branchId) return setError('Please select the admission branch.');
    setSaving(true);
    setError('');
    try {
      const student = await api.post<Student>('/students', {
        name,
        mobile,
        branchId,
        programId,
        courseIds,
        discountPercent: Number(discount) || 0,
      });
      navigate(`/students/${student.id}`);
    } catch (err) {
      setError(errorText(err));
    } finally {
      setSaving(false);
    }
  }

  return (
    <>
      <Typography variant="h5" mb={2}>
        New Admission
      </Typography>

      <Paper sx={{ p: 2, maxWidth: 500 }}>
        <form onSubmit={handleSubmit}>
          <Stack gap={2}>
            <TextField
              select
              label="Admission branch"
              value={branchId || ''}
              onChange={(e) => setBranchId(Number(e.target.value))}
              required
            >
              {branches.map((b) => (
                <MenuItem key={b.id} value={b.id}>
                  {b.code} - {b.name}
                </MenuItem>
              ))}
            </TextField>
            <TextField label="Student name" value={name} onChange={(e) => setName(e.target.value)} required />
            <TextField label="Mobile" placeholder="01712345678" value={mobile} onChange={(e) => setMobile(e.target.value)} required />
            <TextField
              select
              label="Program"
              value={programId || ''}
              onChange={(e) => {
                setProgramId(Number(e.target.value));
                setCourseIds([]);
              }}
              required
            >
              {programs.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {p.name}
                </MenuItem>
              ))}
            </TextField>

            {program && (
              <div>
                <Typography variant="subtitle2">Courses</Typography>
                {program.courses.map((c) => (
                  <div key={c.id}>
                    <FormControlLabel
                      control={<Checkbox checked={courseIds.includes(c.id)} onChange={() => toggleCourse(c.id)} />}
                      label={`${c.name} - ${taka(c.fee)}`}
                    />
                  </div>
                ))}
                <Typography>Total fee: {taka(totalFee)}</Typography>
              </div>
            )}

            <TextField
              label="Discount (%)"
              type="number"
              value={discount}
              onChange={(e) => setDiscount(e.target.value)}
              slotProps={{ htmlInput: { min: 0, max: 100, step: 0.01 } }}
            />

            {error && <Alert severity="error">{error}</Alert>}

            <Button type="submit" variant="contained" disabled={saving || courseIds.length === 0}>
              {saving ? 'Saving...' : 'Admit Student'}
            </Button>
          </Stack>
        </form>
      </Paper>
    </>
  );
}
