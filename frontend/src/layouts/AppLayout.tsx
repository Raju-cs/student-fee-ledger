import { useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router-dom';
import {
  AppBar,
  Box,
  Chip,
  Container,
  Drawer,
  FormControl,
  IconButton,
  InputLabel,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
  MenuItem,
  Select,
  Toolbar,
  Typography,
  useMediaQuery,
  useTheme,
} from '@mui/material';
import DashboardIcon from '@mui/icons-material/SpaceDashboardOutlined';
import PeopleIcon from '@mui/icons-material/PeopleAltOutlined';
import PersonAddIcon from '@mui/icons-material/PersonAddAlt1Outlined';
import ReceiptIcon from '@mui/icons-material/ReceiptLongOutlined';
import SettingsIcon from '@mui/icons-material/TuneOutlined';
import MenuIcon from '@mui/icons-material/Menu';
import StoreIcon from '@mui/icons-material/StorefrontOutlined';
import { useBranch } from '../hooks/useBranch';
import { ErrorBoundary } from '../components/common';

const NAV = [
  { to: '/', label: 'Dashboard', icon: <DashboardIcon /> },
  { to: '/students', label: 'Students', icon: <PeopleIcon /> },
  { to: '/admission', label: 'New admission', icon: <PersonAddIcon /> },
  { to: '/collections', label: 'Daily collection', icon: <ReceiptIcon /> },
  { to: '/setup', label: 'Setup', icon: <SettingsIcon /> },
];

const DRAWER_WIDTH = 228;

function BranchSelector() {
  const { branches, selectedBranch, selectBranch, isLoading } = useBranch();
  if (!isLoading && branches.length === 0) {
    return <Chip color="warning" label="No branches yet — create one in Setup" size="small" />;
  }
  return (
    <FormControl size="small" sx={{ minWidth: 200, bgcolor: 'background.paper', borderRadius: 1 }}>
      <InputLabel id="branch-select-label">Working branch</InputLabel>
      <Select
        labelId="branch-select-label"
        label="Working branch"
        value={selectedBranch?.id ?? ''}
        onChange={(e) => selectBranch(Number(e.target.value))}
        startAdornment={<StoreIcon fontSize="small" sx={{ mr: 1, color: 'text.secondary' }} />}
      >
        {branches.map((b) => (
          <MenuItem key={b.id} value={b.id}>
            {b.code} · {b.name}
          </MenuItem>
        ))}
      </Select>
    </FormControl>
  );
}

export default function AppLayout() {
  const theme = useTheme();
  const desktop = useMediaQuery(theme.breakpoints.up('md'));
  const [open, setOpen] = useState(false);
  const location = useLocation();

  const nav = (
    <List sx={{ pt: 1 }}>
      {NAV.map((item) => (
        <ListItemButton
          key={item.to}
          component={NavLink}
          to={item.to}
          end={item.to === '/'}
          onClick={() => setOpen(false)}
          sx={{
            mx: 1,
            borderRadius: 1,
            '&.active': { bgcolor: 'primary.main', color: 'primary.contrastText', '& .MuiListItemIcon-root': { color: 'inherit' } },
          }}
        >
          <ListItemIcon sx={{ minWidth: 36 }}>{item.icon}</ListItemIcon>
          <ListItemText primary={item.label} />
        </ListItemButton>
      ))}
    </List>
  );

  return (
    <Box sx={{ display: 'flex', minHeight: '100vh', bgcolor: 'background.default' }}>
      <AppBar position="fixed" color="inherit" elevation={0} sx={{ zIndex: (t) => t.zIndex.drawer + 1, borderBottom: 1, borderColor: 'divider' }}>
        <Toolbar sx={{ gap: 2 }}>
          {!desktop && (
            <IconButton edge="start" onClick={() => setOpen(true)} aria-label="Open navigation">
              <MenuIcon />
            </IconButton>
          )}
          <Typography variant="h6" fontWeight={700} noWrap sx={{ flexGrow: 1 }}>
            Fee Ledger
          </Typography>
          <BranchSelector />
        </Toolbar>
      </AppBar>

      <Drawer
        variant={desktop ? 'permanent' : 'temporary'}
        open={desktop || open}
        onClose={() => setOpen(false)}
        sx={{ width: DRAWER_WIDTH, flexShrink: 0, '& .MuiDrawer-paper': { width: DRAWER_WIDTH, boxSizing: 'border-box' } }}
      >
        <Toolbar />
        {nav}
      </Drawer>

      <Box component="main" sx={{ flexGrow: 1, minWidth: 0 }}>
        <Toolbar />
        <Container maxWidth="lg" sx={{ py: 3, px: { xs: 2, sm: 3 } }}>
          <ErrorBoundary key={location.pathname}>
            <Outlet />
          </ErrorBoundary>
        </Container>
      </Box>
    </Box>
  );
}
