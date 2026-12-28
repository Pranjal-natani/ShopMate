// @vitest-environment jsdom
import { cleanup, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { lazy, Suspense } from 'react';
import { Link, MemoryRouter, Outlet, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ErrorBoundary, RouteErrorBoundary } from '@/components/feedback/ErrorBoundary';

let pageIsBroken = true;

function UnreliablePage() {
  if (pageIsBroken) throw new Error('Cannot read properties of undefined');
  return <p>Page content</p>;
}

function AlwaysBrokenPage(): never {
  throw new Error('Render failure');
}

/** Mirrors AppShell: navigation outside the page area, the page inside a route error boundary. */
function Layout() {
  return (
    <>
      <nav>
        <Link to="/healthy">Healthy page</Link>
      </nav>
      <main>
        <RouteErrorBoundary>
          <Outlet />
        </RouteErrorBoundary>
      </main>
    </>
  );
}

beforeEach(() => {
  pageIsBroken = true;
  // React reports every caught render error on the console; keep the test output readable.
  vi.spyOn(console, 'error').mockImplementation(() => {});
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

describe('ErrorBoundary', () => {
  it('renders its children when nothing fails', () => {
    pageIsBroken = false;
    render(
      <ErrorBoundary>
        <UnreliablePage />
      </ErrorBoundary>,
    );

    expect(screen.getByText('Page content')).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('replaces a failed page with a fallback that offers retry, reload and home', () => {
    render(
      <ErrorBoundary>
        <UnreliablePage />
      </ErrorBoundary>,
    );

    const alert = screen.getByRole('alert');
    expect(alert.textContent).toContain('Something went wrong');
    expect(alert.textContent).not.toContain('Cannot read properties'); // no technical details for users
    expect(screen.getByRole('button', { name: /try again/i })).toBeTruthy();
    expect(screen.getByRole('button', { name: /reload page/i })).toBeTruthy();
    expect(screen.getByRole('link', { name: /go to home/i }).getAttribute('href')).toBe('/');
  });

  it('renders the page again after "Try again" once the cause is gone', async () => {
    const user = userEvent.setup();
    render(
      <ErrorBoundary>
        <UnreliablePage />
      </ErrorBoundary>,
    );
    expect(screen.getByRole('alert')).toBeTruthy();

    pageIsBroken = false;
    await user.click(screen.getByRole('button', { name: /try again/i }));

    expect(screen.getByText('Page content')).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('clears the error when the reset key changes', () => {
    const { rerender } = render(
      <ErrorBoundary resetKey="/broken">
        <AlwaysBrokenPage />
      </ErrorBoundary>,
    );
    expect(screen.getByRole('alert')).toBeTruthy();

    rerender(
      <ErrorBoundary resetKey="/healthy">
        <p>Another page</p>
      </ErrorBoundary>,
    );

    expect(screen.getByText('Another page')).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });
});

describe('RouteErrorBoundary', () => {
  it('keeps the layout usable and clears the error after navigating to another page', async () => {
    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/broken']}>
        <Routes>
          <Route element={<Layout />}>
            <Route path="broken" element={<AlwaysBrokenPage />} />
            <Route path="healthy" element={<p>Healthy content</p>} />
          </Route>
        </Routes>
      </MemoryRouter>,
    );
    expect(screen.getByRole('alert')).toBeTruthy();

    await user.click(screen.getByRole('link', { name: 'Healthy page' }));

    expect(screen.getByText('Healthy content')).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('shows a lazily loaded page normally', async () => {
    const LazyPage = lazy(() => Promise.resolve({ default: () => <p>Lazy content</p> }));
    render(
      <MemoryRouter>
        <RouteErrorBoundary>
          <Suspense fallback={<p>Loading</p>}>
            <LazyPage />
          </Suspense>
        </RouteErrorBoundary>
      </MemoryRouter>,
    );

    expect(await screen.findByText('Lazy content')).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('asks for a reload when a lazily loaded page file cannot be downloaded', async () => {
    const MissingPage = lazy(() => Promise.reject(new TypeError('Failed to fetch dynamically imported module: /assets/Page-abc.js')));
    render(
      <MemoryRouter>
        <RouteErrorBoundary>
          <Suspense fallback={<p>Loading</p>}>
            <MissingPage />
          </Suspense>
        </RouteErrorBoundary>
      </MemoryRouter>,
    );

    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('This page could not be loaded');
    // Retrying the same import cannot succeed (React caches the failed module), so only reload is offered.
    expect(screen.queryByRole('button', { name: /try again/i })).toBeNull();
    expect(screen.getByRole('button', { name: /reload page/i })).toBeTruthy();
  });
});
