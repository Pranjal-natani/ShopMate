import { describe, expect, it } from 'vitest';
import { createCustomerSchema } from '@/schemas/forms';

const valid = { name: 'Asha Patel', phone: '98765 43210', creditLimit: '5000', email: 'asha@example.com', password: 'Welcome123' };

function errorFor(field: keyof typeof valid, value: string): string | undefined {
  const result = createCustomerSchema.safeParse({ ...valid, [field]: value });
  return result.success ? undefined : result.error.issues.find((issue) => issue.path[0] === field)?.message;
}

describe('customer registration rules (match the backend)', () => {
  it('accepts a valid customer and trims the text fields', () => {
    const result = createCustomerSchema.parse({ ...valid, name: '  Asha Patel ', email: ' asha@example.com ' });
    expect([result.name, result.email]).toEqual(['Asha Patel', 'asha@example.com']);
  });

  it.each([
    ['name', '   '],
    ['name', 'x'.repeat(101)],
    ['phone', '12345'],
    ['phone', '98765abcde'],
    ['phone', '+123456789012345'], // 16 characters: longer than a stored number
    ['phone', '+91 98765 432100'], // 16 typed characters
    ['creditLimit', '-1'],
    ['creditLimit', '100.555'],
    ['creditLimit', '10000000000'],
    ['email', 'not-an-email'],
    ['password', 'short1A'],
    ['password', 'nouppercase1'],
    ['password', 'NOLOWERCASE1'],
    ['password', 'NoDigitsHere'],
  ] as const)('rejects %s = %j', (field, value) => {
    expect(errorFor(field, value)).toBeDefined();
  });

  it.each([
    ['phone', '+91 98765-43210'],
    ['phone', '123456789012345'],
    ['creditLimit', '0'],
    ['creditLimit', '9999999999.99'],
  ] as const)('accepts %s = %j', (field, value) => {
    expect(errorFor(field, value)).toBeUndefined();
  });
});
