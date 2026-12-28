import { AlertTriangle, Home, RefreshCw, RotateCcw } from 'lucide-react';
import { Component, type ReactNode } from 'react';
import { useLocation } from 'react-router-dom';
import { Button } from '@/components/ui/button';

/** A lazily loaded page whose file could not be downloaded, typically after a new version was deployed. */
function isChunkLoadError(error: unknown): boolean {
  return (
    error instanceof Error &&
    (error.name === 'ChunkLoadError' || /dynamically imported module|Importing a module script failed/i.test(error.message))
  );
}

function ErrorFallback({ error, onRetry }: { error: unknown; onRetry: () => void }) {
  const chunkError = isChunkLoadError(error);
  return (
    <div role="alert" className="flex flex-col items-center justify-center gap-2 px-4 py-16 text-center">
      <div className="mb-1 flex size-11 items-center justify-center rounded-full bg-red-50 text-destructive">
        <AlertTriangle className="size-5" />
      </div>
      <h1 className="font-medium">{chunkError ? 'This page could not be loaded' : 'Something went wrong'}</h1>
      <p className="max-w-md text-sm text-muted-foreground">
        {chunkError
          ? 'A new version of ShopMate may be available, or the connection was interrupted. Reload the page to continue.'
          : 'This page ran into an unexpected problem. Nothing was saved by this error. Try again, or go back to your home page.'}
      </p>
      <div className="mt-2 flex flex-wrap justify-center gap-2">
        {!chunkError && (
          <Button variant="outline" size="sm" onClick={onRetry}>
            <RotateCcw /> Try again
          </Button>
        )}
        <Button variant={chunkError ? 'default' : 'outline'} size="sm" onClick={() => window.location.reload()}>
          <RefreshCw /> Reload page
        </Button>
        <Button variant="outline" size="sm" asChild>
          {/* A full page load on purpose: it also recovers when the router or the app shell itself failed. */}
          <a href="/">
            <Home /> Go to home
          </a>
        </Button>
      </div>
    </div>
  );
}

interface ErrorBoundaryProps {
  children: ReactNode;
  /** The error is cleared when this value changes, for example the current path after navigating. */
  resetKey?: unknown;
}

interface ErrorBoundaryState {
  failed: boolean;
  error: unknown;
  resetKey: unknown;
}

/**
 * Shows a recoverable fallback instead of a blank screen when rendering fails or a page file cannot be loaded.
 * API errors are not affected: queries and mutations report them through their own error states. React itself logs
 * the caught error to the console.
 */
export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  constructor(props: ErrorBoundaryProps) {
    super(props);
    this.state = { failed: false, error: null, resetKey: props.resetKey };
  }

  static getDerivedStateFromError(error: unknown): Partial<ErrorBoundaryState> {
    return { failed: true, error };
  }

  static getDerivedStateFromProps(props: ErrorBoundaryProps, state: ErrorBoundaryState): Partial<ErrorBoundaryState> | null {
    return props.resetKey === state.resetKey ? null : { failed: false, error: null, resetKey: props.resetKey };
  }

  private readonly reset = () => this.setState({ failed: false, error: null });

  override render(): ReactNode {
    return this.state.failed ? <ErrorFallback error={this.state.error} onRetry={this.reset} /> : this.props.children;
  }
}

export function RouteErrorBoundary({ children }: { children: ReactNode }) {
  const { pathname } = useLocation();
  return <ErrorBoundary resetKey={pathname}>{children}</ErrorBoundary>;
}
