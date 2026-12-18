import { NavLink, Outlet } from 'react-router-dom';
import { AppBar, Box, Button, Container, MenuItem, TextField, Toolbar, Typography } from '@mui/material';
import { useBranch } from './BranchContext';

const links = [
  { to: '/students', label: 'Students' },
  { to: '/admission', label: 'New Admission' },
  { to: '/collections', label: 'Daily Collection' },
  { to: '/setup', label: 'Setup' },
];

export default function Layout() {
  const { branches, branch, setBranchId } = useBranch();

  return (
    <>
      <AppBar position="static">
        <Toolbar sx={{ gap: 1, flexWrap: 'wrap' }}>
          <Typography variant="h6" sx={{ mr: 2 }}>
            Fee Ledger
          </Typography>
          {links.map((l) => (
            <Button
              key={l.to}
              component={NavLink}
              to={l.to}
              color="inherit"
              sx={{ '&.active': { textDecoration: 'underline' } }}
            >
              {l.label}
            </Button>
          ))}
          <Box sx={{ flexGrow: 1 }} />
          <Typography>Branch:</Typography>
          <TextField
            select
            size="small"
            value={branch?.id ?? ''}
            onChange={(e) => setBranchId(Number(e.target.value))}
            sx={{ minWidth: 180, bgcolor: 'white', borderRadius: 1 }}
          >
            {branches.map((b) => (
              <MenuItem key={b.id} value={b.id}>
                {b.code} - {b.name}
              </MenuItem>
            ))}
          </TextField>
        </Toolbar>
      </AppBar>
      <Container sx={{ py: 3 }}>
        <Outlet />
      </Container>
    </>
  );
}
