import { Link as RouterLink } from 'react-router-dom';
import { Button, Stack, Typography } from '@mui/material';

export default function NotFoundPage() {
  return (
    <Stack alignItems="center" gap={2} py={8}>
      <Typography variant="h5">Page not found</Typography>
      <Button variant="contained" component={RouterLink} to="/">
        Go to dashboard
      </Button>
    </Stack>
  );
}
