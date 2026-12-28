import { describe, expect, it } from 'vitest';
import { parseSession } from '@/services/session';
import { addDaysIso, isIsoDate, monthStart, todayIn } from '@/utils/dates';
import { clampPage } from '@/utils/paging';
import { fileNameFromDisposition } from '@/utils/download';
import { formatDate, formatDateTime, formatQuantity, formatRemaining, formatTimestampDate } from '@/utils/format';

describe('parseSession', () => {
  const now = Date.parse('2026-12-21T10:00:00Z');
  const valid = { accessToken: 'token', expiresAt: '2026-12-21T11:00:00+00:00', role: 'CUSTOMER', mustChangePassword: true };

  it('restores a valid stored session', () => {
    expect(parseSession(JSON.stringify(valid), now)).toEqual(valid);
  });

  it('discards expired, malformed or unknown-role sessions', () => {
    expect(parseSession(JSON.stringify({ ...valid, expiresAt: '2026-12-21T09:59:59Z' }), now)).toBeNull();
    expect(parseSession(JSON.stringify({ ...valid, role: 'ROOT' }), now)).toBeNull();
    expect(parseSession('{not json', now)).toBeNull();
    expect(parseSession(null, now)).toBeNull();
  });
});

describe('dates', () => {
  it('computes today in the shop time zone', () => {
    // 20:00 UTC is already the next day in India (UTC+5:30).
    expect(todayIn('Asia/Kolkata', new Date('2026-12-20T20:00:00Z'))).toBe('2026-12-21');
    expect(todayIn('UTC', new Date('2026-12-20T20:00:00Z'))).toBe('2026-12-20');
  });

  it('does calendar arithmetic without time zones', () => {
    expect(addDaysIso('2026-12-28', 7)).toBe('2027-01-04');
    expect(monthStart('2026-12-21')).toBe('2026-12-01');
    expect(isIsoDate('2026-02-29')).toBe(false);
    expect(isIsoDate('2028-02-29')).toBe(true);
  });
});

describe('formatting', () => {
  it('shows business dates without shifting them', () => {
    expect(formatDate('2026-12-01')).toBe('01 Dec 2026');
  });

  it('shows timestamps on the shop calendar, not the UTC date', () => {
    // 19:51 UTC on 24 Dec is 01:21 on 25 Dec in India (UTC+5:30).
    expect(formatDateTime('2026-12-24T19:51:27.107Z')).toBe('25 Dec 2026, 01:21');
    expect(formatTimestampDate('2026-12-24T19:51:27.107Z')).toBe('25 Dec 2026');
    expect(formatTimestampDate('2026-12-24T19:51:27Z', 'UTC')).toBe('24 Dec 2026');
    expect(formatDateTime(null)).toBe('—');
  });

  it('formats the session countdown', () => {
    expect(formatRemaining(299_001)).toBe('5:00');
    expect(formatRemaining(61_000)).toBe('1:01');
    expect(formatRemaining(-5)).toBe('0:00');
  });

  it('formats quantities with their unit', () => {
    expect(formatQuantity(1.5, 'KG')).toBe('1.5 kg');
    expect(formatQuantity(2.5, 'LITRE')).toBe('2.5 L');
  });
});

describe('clampPage', () => {
  it('keeps valid pages and moves out-of-range pages to the nearest existing one', () => {
    expect(clampPage(2, 3)).toBe(2);
    expect(clampPage(9, 3)).toBe(3);
    expect(clampPage(0, 3)).toBe(1);
    expect(clampPage(Number.NaN, 3)).toBe(1);
    expect(clampPage(4, 0)).toBe(4);
  });
});

describe('fileNameFromDisposition', () => {
  it('reads plain and RFC 5987 file names', () => {
    expect(fileNameFromDisposition('attachment; filename=ShopMate_Sales_2026-12-01_2026-12-20.xlsx', 'x')).toBe('ShopMate_Sales_2026-12-01_2026-12-20.xlsx');
    expect(fileNameFromDisposition('attachment; filename="a b.pdf"; filename*=UTF-8\'\'a%20b.pdf', 'x')).toBe('a b.pdf');
    expect(fileNameFromDisposition(undefined, 'fallback.pdf')).toBe('fallback.pdf');
  });
});
