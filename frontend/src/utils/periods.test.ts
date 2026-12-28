import { describe, expect, it } from 'vitest';
import { matchPeriod, periodRange } from '@/utils/periods';

describe('periodRange', () => {
  const today = '2026-12-21';

  it('ends today and starts at the right day', () => {
    expect(periodRange('today', today)).toEqual({ from: '2026-12-21', to: '2026-12-21' });
    expect(periodRange('7d', today)).toEqual({ from: '2026-12-15', to: '2026-12-21' });
    expect(periodRange('month', today)).toEqual({ from: '2026-12-01', to: '2026-12-21' });
    expect(periodRange('30d', today)).toEqual({ from: '2026-11-22', to: '2026-12-21' });
    expect(periodRange('90d', today)).toEqual({ from: '2026-09-23', to: '2026-12-21' });
  });

  it('crosses month and year boundaries', () => {
    expect(periodRange('7d', '2027-01-03')).toEqual({ from: '2026-12-28', to: '2027-01-03' });
  });
});

describe('matchPeriod', () => {
  it('recognizes presets and reports custom ranges as null', () => {
    const today = '2026-12-21';
    expect(matchPeriod(periodRange('7d', today), today)).toBe('7d');
    expect(matchPeriod({ from: '2026-12-01', to: '2026-12-21' }, today)).toBe('month');
    expect(matchPeriod({ from: '2026-12-02', to: '2026-12-20' }, today)).toBeNull();
  });
});
