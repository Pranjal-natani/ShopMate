import { describe, expect, it } from 'vitest';
import { applyCurrentPrices, evaluateCart, stepQuantity, toSaleItems, type CartLine } from '@/features/sales/cart';
import type { MeasurementUnit, ProductResponse } from '@/types/api';

function product(productId: number, unit: MeasurementUnit, sellingPrice: number): ProductResponse {
  return { productId, name: `Product ${productId}`, unit, sellingPrice, isActive: true, createdAt: '2026-12-01T00:00:00Z', updatedAt: null };
}

describe('evaluateCart', () => {
  it('previews line totals and the sale total for mixed units', () => {
    const lines: CartLine[] = [
      { product: product(1, 'KG', 80), quantity: '1.5' },
      { product: product(2, 'LITRE', 64.5), quantity: '2.5' },
      { product: product(3, 'GRAM', 0.4), quantity: '750' },
      { product: product(4, 'PIECE', 12.25), quantity: '2' },
    ];
    const cart = evaluateCart(lines);
    expect(cart.valid).toBe(true);
    expect(cart.lines.map((line) => line.lineTotalCents)).toEqual([12000n, 16125n, 30000n, 2450n]);
    expect(cart.totalCents).toBe(60575n);
  });

  it('marks invalid lines and excludes them from the total', () => {
    const cart = evaluateCart([
      { product: product(1, 'PIECE', 10), quantity: '1.5' },
      { product: product(2, 'KG', 10), quantity: '2' },
    ]);
    expect(cart.valid).toBe(false);
    expect(cart.lines[0].error).toMatch(/whole numbers/);
    expect(cart.totalCents).toBe(2000n);
  });

  it('rejects lines worth less than one paisa, like the backend', () => {
    const cart = evaluateCart([{ product: product(1, 'GRAM', 0.01), quantity: '0.001' }]);
    expect(cart.valid).toBe(false);
    expect(cart.lines[0].error).toMatch(/less than/);
  });

  it('is not valid when empty', () => {
    expect(evaluateCart([]).valid).toBe(false);
  });
});

describe('applyCurrentPrices', () => {
  it('updates changed prices and marks deactivated products unavailable', () => {
    const lines: CartLine[] = [
      { product: product(1, 'KG', 80), quantity: '1.5' },
      { product: product(2, 'PIECE', 10), quantity: '2' },
      { product: product(3, 'LITRE', 50), quantity: '1' },
    ];
    const check = applyCurrentPrices(lines, [product(1, 'KG', 90), product(3, 'LITRE', 50)]);
    expect(check.changed).toEqual(['Product 1']);
    expect(check.unavailable).toEqual(['Product 2']);
    expect(check.lines[0].product.sellingPrice).toBe(90);
    expect(check.lines[1].unavailable).toBe(true);
    const cart = evaluateCart(check.lines);
    expect(cart.valid).toBe(false);
    expect(cart.lines[1].error).toMatch(/No longer available/);
    expect(cart.totalCents).toBe(18500n); // 1.5 x 90 + 1 x 50
  });

  it('reports nothing when prices are unchanged', () => {
    const lines: CartLine[] = [{ product: product(1, 'KG', 80), quantity: '1' }];
    const check = applyCurrentPrices(lines, [product(1, 'KG', 80)]);
    expect(check.changed).toEqual([]);
    expect(check.unavailable).toEqual([]);
  });
});

describe('toSaleItems', () => {
  it('sends only product ids and quantities (never prices)', () => {
    const items = toSaleItems([{ product: product(7, 'KG', 99), quantity: ' 1.25 ' }]);
    expect(items).toEqual([{ productId: 7, quantity: 1.25 }]);
  });
});

describe('stepQuantity', () => {
  it.each<[MeasurementUnit, string, string, string]>([
    ['PIECE', '2', '3', '1'],
    ['PACKET', '5', '6', '4'],
    ['GRAM', '100', '150', '50'],
    ['KG', '1.5', '2', '1'],
    ['LITRE', '2.5', '3', '2'],
  ])('steps %s from %s up to %s and down to %s', (unit, quantity, up, down) => {
    expect(stepQuantity(unit, quantity, 1)).toBe(up);
    expect(stepQuantity(unit, quantity, -1)).toBe(down);
  });

  it.each<[MeasurementUnit, string]>([
    ['PIECE', '1'],
    ['PACKET', '1'],
    ['GRAM', '50'],
    ['KG', '0.5'],
    ['LITRE', '0.5'],
  ])('never steps %s below one step (%s)', (unit, minimum) => {
    expect(stepQuantity(unit, minimum, -1)).toBe(minimum);
    expect(stepQuantity(unit, '0', -1)).toBe(minimum);
  });

  it('raises a quantity below one step to one step when decreasing', () => {
    expect(stepQuantity('GRAM', '30', -1)).toBe('50');
    expect(stepQuantity('KG', '0.25', -1)).toBe('0.5');
    expect(stepQuantity('PIECE', '-3', 1)).toBe('1');
  });

  it('keeps decimals of the current quantity and rounds the result to 3 decimal places', () => {
    expect(stepQuantity('KG', '1.25', 1)).toBe('1.75');
    expect(stepQuantity('LITRE', '0.75', -1)).toBe('0.5');
    expect(stepQuantity('KG', '1.0004', 1)).toBe('1.5');
    expect(stepQuantity('KG', '2.0006', -1)).toBe('1.501');
    expect(stepQuantity('GRAM', '100.5', 1)).toBe('150.5');
  });

  it('treats an empty or non-numeric quantity as 0', () => {
    expect(stepQuantity('KG', '', 1)).toBe('0.5');
    expect(stepQuantity('PIECE', 'abc', 1)).toBe('1');
    expect(stepQuantity('GRAM', ' ', -1)).toBe('50');
  });

  it('accepts surrounding spaces like the quantity input', () => {
    expect(stepQuantity('KG', ' 1.5 ', 1)).toBe('2');
  });
});
