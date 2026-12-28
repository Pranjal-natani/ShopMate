import { Bar, BarChart, CartesianGrid, Cell, Pie, PieChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { EmptyState } from '@/components/feedback/States';
import { CHART_COLORS } from '@/components/charts/colors';
import { formatMoney, formatMoneyCompact } from '@/utils/format';

export interface BarDatum {
  label: string;
  value: number;
}

function MoneyTooltip({ active, payload, label }: { active?: boolean; payload?: { value?: number | string; name?: string }[]; label?: string | number }) {
  if (!active || !payload || payload.length === 0) return null;
  return (
    <div className="rounded-lg border bg-card px-3 py-2 text-xs shadow-md">
      {label !== undefined && <p className="mb-1 font-medium">{label}</p>}
      {payload.map((entry, index) => (
        <p key={index} className="tabular text-muted-foreground">
          {entry.name ? `${entry.name}: ` : ''}
          <span className="font-medium text-foreground">{formatMoney(Number(entry.value ?? 0))}</span>
        </p>
      ))}
    </div>
  );
}

export function MoneyBarChart({ data, color = CHART_COLORS.blue, height = 240, emptyText = 'No data for this period' }: { data: BarDatum[]; color?: string; height?: number; emptyText?: string }) {
  if (data.length === 0) return <EmptyState title={emptyText} className="py-10" />;
  return (
    <div style={{ height }} className="w-full">
      <ResponsiveContainer width="100%" height="100%">
        <BarChart data={data} margin={{ top: 8, right: 8, bottom: 0, left: 0 }}>
          <CartesianGrid strokeDasharray="3 3" vertical={false} stroke="#e2e8f0" />
          <XAxis dataKey="label" tickLine={false} axisLine={false} fontSize={11} tickMargin={8} interval="preserveStartEnd" />
          <YAxis tickLine={false} axisLine={false} fontSize={11} width={56} tickFormatter={(value: number) => formatMoneyCompact(value)} />
          <Tooltip cursor={{ fill: '#f1f5f9' }} content={<MoneyTooltip />} />
          <Bar dataKey="value" name="Amount" fill={color} radius={[4, 4, 0, 0]} maxBarSize={36} isAnimationActive={false} />
        </BarChart>
      </ResponsiveContainer>
    </div>
  );
}

export interface PieDatum {
  name: string;
  value: number;
  color: string;
}

export function MoneyDonutChart({ data, height = 220, emptyText = 'No data for this period' }: { data: PieDatum[]; height?: number; emptyText?: string }) {
  const total = data.reduce((sum, item) => sum + item.value, 0);
  if (total <= 0) return <EmptyState title={emptyText} className="py-10" />;
  return (
    <div className="flex flex-col items-center gap-4 sm:flex-row">
      <div style={{ height }} className="w-full sm:w-1/2">
        <ResponsiveContainer width="100%" height="100%">
          <PieChart>
            <Pie data={data} dataKey="value" nameKey="name" innerRadius="58%" outerRadius="88%" paddingAngle={2} strokeWidth={0} isAnimationActive={false}>
              {data.map((item) => (
                <Cell key={item.name} fill={item.color} />
              ))}
            </Pie>
            <Tooltip content={<MoneyTooltip />} />
          </PieChart>
        </ResponsiveContainer>
      </div>
      <ul className="w-full space-y-2 text-sm sm:w-1/2">
        {data.map((item) => (
          <li key={item.name} className="flex items-center justify-between gap-3">
            <span className="flex items-center gap-2">
              <span className="size-2.5 rounded-full" style={{ backgroundColor: item.color }} aria-hidden />
              {item.name}
            </span>
            <span className="tabular font-medium">{formatMoney(item.value)}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}
