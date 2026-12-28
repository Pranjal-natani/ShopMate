import type { ComponentProps, ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { Button } from '@/components/ui/button';

/** A navigation button; when disabled it renders a real disabled button instead of a link. */
export function LinkButton({
  to,
  disabled = false,
  title,
  children,
  ...props
}: { to: string; disabled?: boolean; title?: string; children: ReactNode } & Pick<ComponentProps<typeof Button>, 'variant' | 'size' | 'className'>) {
  if (disabled) {
    return (
      <Button disabled title={title} {...props}>
        {children}
      </Button>
    );
  }
  return (
    <Button asChild {...props}>
      <Link to={to}>{children}</Link>
    </Button>
  );
}
