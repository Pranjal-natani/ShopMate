import { formatDate, formatMoney } from '@/utils/format';

/*
 * Human-readable reference numbers, derived from the record ids the API already returns.
 * They are unique (ids are unique), never change (ids never change) and need no extra data, so they work
 * everywhere an id is available. The API still uses plain numeric ids.
 *
 * SALE-0001, PAY-0001, CUST-0001. Ids above 9999 simply grow (SALE-12345).
 */

function pad(id: number): string {
  return String(Math.trunc(id)).padStart(4, '0');
}

export function saleRef(id: number): string {
  return `SALE-${pad(id)}`;
}

export function paymentRef(id: number): string {
  return `PAY-${pad(id)}`;
}

export function customerRef(id: number): string {
  return `CUST-${pad(id)}`;
}

/**
 * Notification texts are written by the server with plain ids ("purchase #12"), plain numbers ("300.00"), ISO dates
 * ("2026-12-25") and from the shop's point of view ("received"). Show them the way the rest of the app does:
 * reference numbers, rupee amounts, readable dates, and the customer's point of view.
 */
export function friendlyNotificationMessage(message: string): string {
  return message
    .replace(/Credit purchase #(\d+)/g, (_, id: string) => `Purchase ${saleRef(Number(id))}`)
    .replace(/purchase #(\d+)/g, (_, id: string) => saleRef(Number(id)))
    .replace(/^Payment #(\d+) of /, (_, id: string) => `Your payment ${paymentRef(Number(id))} of `)
    .replace(/^Payment of /, 'Your payment of ')
    .replace(/ received on /, ' recorded on ')
    .replace(/\b\d{4}-\d{2}-\d{2}\b/g, (iso) => formatDate(iso))
    .replace(/(?<![\d₹.,-])\d+(?:,\d{3})*\.\d{2}(?![\d-])/g, (amount) => formatMoney(Number(amount.replace(/,/g, ''))));
}
