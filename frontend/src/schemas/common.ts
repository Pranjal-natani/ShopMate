import { z } from 'zod';
import { amountError } from '@/utils/decimal';
import { isIsoDate } from '@/utils/dates';

/** Backend password policy: at least 8 characters with upper-case, lower-case and a digit. */
export const passwordSchema = z
  .string()
  .min(8, 'Use at least 8 characters.')
  .max(128, 'Use at most 128 characters.')
  .regex(/[A-Z]/, 'Include an upper-case letter.')
  .regex(/[a-z]/, 'Include a lower-case letter.')
  .regex(/\d/, 'Include a digit.');

export const PASSWORD_HINT = 'At least 8 characters, with upper-case, lower-case and a digit.';

export const emailSchema = z.string().trim().min(1, 'Enter an email address.').max(256, 'Email is too long.').pipe(z.email('Enter a valid email address.'));

export const fullNameSchema = z.string().trim().min(1, 'Enter the full name.').max(100, 'Use at most 100 characters.');

export const PHONE_MAX_LENGTH = 15;

const PHONE_MESSAGE = 'Enter 10 to 15 digits, or + followed by 10 to 14 digits.';

/**
 * 10–15 digits with an optional leading +; spaces and dashes are allowed (the server removes them). The typed text
 * is limited to 15 characters, so the stored number (including the +) always fits its 15-character column.
 */
function isValidPhone(value: string): boolean {
  return /^\+?\d{10,15}$/.test(value.replace(/[\s-]/g, ''));
}

export const phoneSchema = z.string().trim().min(1, 'Enter a phone number.').max(PHONE_MAX_LENGTH, 'Use at most 15 characters.').refine(isValidPhone, PHONE_MESSAGE);

export const optionalPhoneSchema = z
  .string()
  .trim()
  .max(PHONE_MAX_LENGTH, 'Use at most 15 characters.')
  .refine((value) => value === '' || isValidPhone(value), PHONE_MESSAGE);

/** Money typed as text, validated exactly (> 0 unless allowZero, at most 2 decimals). */
export function moneySchema(options: { allowZero?: boolean } = {}) {
  return z.string().superRefine((value, context) => {
    const message = amountError(value, options);
    if (message) context.addIssue({ code: 'custom', message });
  });
}

export const isoDateSchema = z.string().refine(isIsoDate, 'Enter a valid date.');

export function newPasswordFields() {
  return z
    .object({ newPassword: passwordSchema, confirmPassword: z.string().min(1, 'Confirm the new password.') })
    .refine((value) => value.newPassword === value.confirmPassword, { path: ['confirmPassword'], message: 'The passwords do not match.' });
}
