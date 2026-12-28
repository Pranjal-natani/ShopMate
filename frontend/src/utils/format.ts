import { format, isValid, parseISO } from 'date-fns';
import type { MeasurementUnit } from '@/types/api';
import { DEFAULT_TIME_ZONE, zonedDateTime, type ZonedDateTime } from '@/utils/dates';

const moneyFormatter = new Intl.NumberFormat('en-IN', {
  style: 'currency',
  currency: 'INR',
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

const compactMoneyFormatter = new Intl.NumberFormat('en-IN', {
  style: 'currency',
  currency: 'INR',
  notation: 'compact',
  maximumFractionDigits: 1,
});

/** Money with 2 decimals, for example "₹1,250.00". */
export function formatMoney(value: number | null | undefined): string {
  return value === null || value === undefined ? '—' : moneyFormatter.format(value);
}

export function formatMoneyCompact(value: number): string {
  return compactMoneyFormatter.format(value);
}

const UNIT_LABELS: Record<MeasurementUnit, string> = {
  KG: 'kg',
  GRAM: 'g',
  LITRE: 'L',
  PIECE: 'pc',
  PACKET: 'pkt',
};

export const UNIT_NAMES: Record<MeasurementUnit, string> = {
  KG: 'Kilogram (kg)',
  GRAM: 'Gram (g)',
  LITRE: 'Litre (L)',
  PIECE: 'Piece',
  PACKET: 'Packet',
};

export function unitLabel(unit: MeasurementUnit): string {
  return UNIT_LABELS[unit];
}

/** Quantity with up to 3 decimals and its unit, for example "1.5 kg". */
export function formatQuantity(quantity: number, unit: MeasurementUnit): string {
  const text = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 3 }).format(quantity);
  return `${text} ${unitLabel(unit)}`;
}

/** A yyyy-MM-dd business date, displayed as "21 Dec 2026" without any time-zone conversion. */
export function formatDate(value: string | null | undefined): string {
  if (!value) return '—';
  const date = parseISO(value);
  return isValid(date) ? format(date, 'dd MMM yyyy') : value;
}

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

function zoned(value: string | null | undefined, timeZone: string): ZonedDateTime | null {
  if (!value) return null;
  const date = parseISO(value);
  return isValid(date) ? zonedDateTime(date, timeZone) : null;
}

function twoDigits(value: number): string {
  return String(value).padStart(2, '0');
}

/**
 * A UTC timestamp shown in the shop's time zone, for example "25 Dec 2026, 01:21". Using the shop zone (not the
 * browser's, and never the UTC date part) keeps every date on screen on the same calendar as sale and due dates.
 */
export function formatDateTime(value: string | null | undefined, timeZone: string = DEFAULT_TIME_ZONE): string {
  const t = zoned(value, timeZone);
  if (!t) return value || '—';
  return `${twoDigits(t.day)} ${MONTHS[t.month - 1]} ${t.year}, ${twoDigits(t.hour)}:${twoDigits(t.minute)}`;
}

/** The shop-calendar date of a UTC timestamp, for example a registration time shown as "25 Dec 2026". */
export function formatTimestampDate(value: string | null | undefined, timeZone: string = DEFAULT_TIME_ZONE): string {
  const t = zoned(value, timeZone);
  if (!t) return value || '—';
  return `${twoDigits(t.day)} ${MONTHS[t.month - 1]} ${t.year}`;
}

export function formatCount(value: number): string {
  return new Intl.NumberFormat('en-IN').format(value);
}

export function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  if (parts.length === 0) return '?';
  return (parts[0][0] + (parts.length > 1 ? parts[parts.length - 1][0] : '')).toUpperCase();
}

export function titleCase(value: string): string {
  return value
    .toLowerCase()
    .split('_')
    .map((part) => part.charAt(0).toUpperCase() + part.slice(1))
    .join(' ');
}

/** Remaining time as m:ss, rounded up to the next second (session countdown). */
export function formatRemaining(ms: number): string {
  const total = Math.max(0, Math.ceil(ms / 1000));
  const minutes = Math.floor(total / 60);
  const seconds = total % 60;
  return `${minutes}:${String(seconds).padStart(2, '0')}`;
}

/** "1 sale", "2 sales". Pass the plural form for irregular words. */
export function pluralize(count: number, singular: string, plural: string = `${singular}s`): string {
  return `${formatCount(count)} ${count === 1 ? singular : plural}`;
}
