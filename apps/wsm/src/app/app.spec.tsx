import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

import App from './app';

describe('App', () => {
  it('should render successfully', () => {
    const { baseElement } = render(
      <MemoryRouter initialEntries={['/claims']}>
        <App />
      </MemoryRouter>
    );
    expect(baseElement).toBeTruthy();
  });

  it('should show claims page at /claims', () => {
    render(
      <MemoryRouter initialEntries={['/claims']}>
        <App />
      </MemoryRouter>
    );
    expect(screen.getAllByText('Claims').length).toBeGreaterThan(0);
  });
});
