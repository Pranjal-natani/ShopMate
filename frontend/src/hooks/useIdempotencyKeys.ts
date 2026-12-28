import { useState } from 'react';
import { IdempotencyKeyManager } from '@/utils/idempotency';

/** The Idempotency-Key manager of one form: created on the first render and kept until the component unmounts. */
export function useIdempotencyKeys(): IdempotencyKeyManager {
  const [keys] = useState(() => new IdempotencyKeyManager());
  return keys;
}
