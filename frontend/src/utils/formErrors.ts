import type { FieldValues, Path, UseFormSetError } from 'react-hook-form';
import { ApiError, errorMessage } from '@/utils/errors';

/**
 * Shows a server-side validation failure next to the matching field.
 * `fields` maps form fields to words that identify them in the backend message
 * (for example email: /email/i). Returns the message when no field matched, for a form-level alert.
 */
export function applyServerError<T extends FieldValues>(
  error: unknown,
  setError: UseFormSetError<T>,
  fields: Partial<Record<Path<T>, RegExp>>,
): string | null {
  const message = errorMessage(error);
  if (!(error instanceof ApiError) || error.status !== 400) return message;

  // ASP.NET Core validation responses name the field directly.
  for (const [serverField, messages] of Object.entries(error.fieldErrors)) {
    const match = (Object.keys(fields) as Path<T>[]).find((field) => field.toLowerCase() === serverField.replace(/^\$\./, '').toLowerCase());
    if (match && messages.length > 0) {
      setError(match, { type: 'server', message: messages.join(' ') });
      return null;
    }
  }
  for (const [field, pattern] of Object.entries(fields) as [Path<T>, RegExp][]) {
    if (pattern.test(message)) {
      setError(field, { type: 'server', message });
      return null;
    }
  }
  return message;
}
