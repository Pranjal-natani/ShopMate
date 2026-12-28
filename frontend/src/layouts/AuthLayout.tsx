import { CheckCircle2 } from 'lucide-react';
import type { ReactNode } from 'react';
import { Logo } from '@/components/common/Logo';

const HIGHLIGHTS = ['Record credit sales in a few clicks', 'Track payments, balances and due dates', 'Keep every customer account up to date'];

export default function AuthLayout({ children }: { children: ReactNode }) {
  return (
    <div className="grid min-h-full lg:grid-cols-2">
      <div className="hidden flex-col justify-between bg-sidebar p-10 text-sidebar-foreground lg:flex">
        <Logo inverted subtitle="Shop Credit Management" />
        <div className="max-w-md">
          <h2 className="text-3xl leading-tight font-semibold text-white">Credit sales and payments, in one place.</h2>
          <ul className="mt-6 space-y-3">
            {HIGHLIGHTS.map((item) => (
              <li key={item} className="flex items-start gap-3 text-sm">
                <CheckCircle2 className="mt-0.5 size-4 shrink-0 text-emerald-400" aria-hidden />
                {item}
              </li>
            ))}
          </ul>
        </div>
        <div aria-hidden />
      </div>
      <div className="flex items-center justify-center px-4 py-10 sm:px-8">
        <div className="w-full max-w-sm">
          <div className="mb-8 lg:hidden">
            <Logo subtitle="Shop Credit Management" />
          </div>
          {children}
        </div>
      </div>
    </div>
  );
}
