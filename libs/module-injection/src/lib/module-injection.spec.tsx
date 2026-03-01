import { render, screen } from '@testing-library/react';
import { describe, it, expect, vi } from 'vitest';
import { ModuleInjection } from './module-injection';
import { PermissionError } from './error-boundary';

// Component that throws PermissionError on render
function ThrowPermissionError() {
  throw new PermissionError('Missing financial.adjust role');
  return null;
}

describe('ModuleInjection Component', () => {
  it('should render header and body when permitted', () => {
    render(
      <ModuleInjection isPermitted={true}>
        <ModuleInjection.Header title="Test Title" />
        <ModuleInjection.PermissionGate>
          <ModuleInjection.Body>
            <div>Body Content</div>
          </ModuleInjection.Body>
        </ModuleInjection.PermissionGate>
      </ModuleInjection>
    );

    expect(screen.getByText('Test Title')).toBeTruthy();
    expect(screen.getByText('Body Content')).toBeTruthy();
  });

  it('should render fallback when PermissionError is thrown', () => {
    // Suppress React error boundary console.error noise
    const consoleSpy = vi.spyOn(console, 'error').mockImplementation(() => { /* suppress error boundary noise */ });

    render(
      <ModuleInjection>
        <ModuleInjection.Header title="Test Title" />
        <ModuleInjection.PermissionGate fallback={<div>Custom Fallback</div>}>
          <ThrowPermissionError />
        </ModuleInjection.PermissionGate>
      </ModuleInjection>
    );

    expect(screen.getByText('Test Title')).toBeTruthy();
    expect(screen.getByText('Custom Fallback')).toBeTruthy();

    consoleSpy.mockRestore();
  });

  it('should render footer content', () => {
    render(
      <ModuleInjection>
        <ModuleInjection.Footer>
          <button>Action</button>
        </ModuleInjection.Footer>
      </ModuleInjection>
    );

    expect(screen.getByText('Action')).toBeTruthy();
  });
});
