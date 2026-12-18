import { NavLink, Outlet } from 'react-router-dom';
import { AppBar, Button, Container, Toolbar, Typography } from '@mui/material';

const links = [
  { to: '/students', label: 'Students' },
  { to: '/admission', label: 'New Admission' },
  { to: '/collections', label: 'Daily Collection' },
  { to: '/setup', label: 'Setup' },
];

export default function Layout() {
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
        </Toolbar>
      </AppBar>
      <Container sx={{ py: 3 }}>
        <Outlet />
      </Container>
    </>
  );
}
