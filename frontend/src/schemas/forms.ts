import { z } from 'zod';
import { MEASUREMENT_UNITS, PAYMENT_METHODS } from '@/types/api';
import { emailSchema, fullNameSchema, isoDateSchema, moneySchema, optionalPhoneSchema, passwordSchema, phoneSchema } from '@/schemas/common';

export const loginSchema = z.object({
  email: emailSchema,
  password: z.string().min(1, 'Enter your password.'),
});
export type LoginForm = z.infer<typeof loginSchema>;

export const changePasswordSchema = z
  .object({
    currentPassword: z.string().min(1, 'Enter your current password.'),
    newPassword: passwordSchema,
    confirmPassword: z.string().min(1, 'Confirm the new password.'),
  })
  .refine((value) => value.newPassword === value.confirmPassword, { path: ['confirmPassword'], message: 'The passwords do not match.' })
  .refine((value) => value.newPassword !== value.currentPassword, { path: ['newPassword'], message: 'Choose a password different from the current one.' });
export type ChangePasswordForm = z.infer<typeof changePasswordSchema>;

export const resetPasswordSchema = z
  .object({ newPassword: passwordSchema, confirmPassword: z.string().min(1, 'Confirm the new password.') })
  .refine((value) => value.newPassword === value.confirmPassword, { path: ['confirmPassword'], message: 'The passwords do not match.' });
export type ResetPasswordForm = z.infer<typeof resetPasswordSchema>;

export const accountSchema = z.object({ fullName: fullNameSchema, email: emailSchema, password: passwordSchema });
export type AccountForm = z.infer<typeof accountSchema>;

export const profileSchema = z.object({ fullName: fullNameSchema, email: emailSchema });
export type ProfileForm = z.infer<typeof profileSchema>;

export const shopSchema = z.object({
  name: z.string().trim().min(1, 'Enter the shop name.').max(100, 'Use at most 100 characters.'),
  address: z.string().trim().max(250, 'Use at most 250 characters.'),
  phone: optionalPhoneSchema,
});
export type ShopForm = z.infer<typeof shopSchema>;

const customerName = z.string().trim().min(1, 'Enter the customer name.').max(100, 'Use at most 100 characters.');

export const createCustomerSchema = z.object({
  name: customerName,
  phone: phoneSchema,
  creditLimit: moneySchema({ allowZero: true }),
  email: emailSchema,
  password: passwordSchema,
});
export type CreateCustomerForm = z.infer<typeof createCustomerSchema>;

export const updateCustomerSchema = z.object({ name: customerName, phone: phoneSchema });
export type UpdateCustomerForm = z.infer<typeof updateCustomerSchema>;

export const creditLimitSchema = z.object({ creditLimit: moneySchema({ allowZero: true }) });
export type CreditLimitForm = z.infer<typeof creditLimitSchema>;

export const productSchema = z.object({
  name: z.string().trim().min(1, 'Enter the product name.').max(100, 'Use at most 100 characters.'),
  sellingPrice: moneySchema(),
  unit: z.enum(MEASUREMENT_UNITS as [string, ...string[]], 'Choose a unit.'),
});
export type ProductForm = z.infer<typeof productSchema>;

export const paymentSchema = z.object({
  amount: moneySchema(),
  method: z.enum(PAYMENT_METHODS as [string, ...string[]], 'Choose Cash or UPI.'),
  paymentDate: isoDateSchema,
});
export type PaymentForm = z.infer<typeof paymentSchema>;
