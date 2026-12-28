import { useDues, useLedger, useMyCustomer } from '@/features/customers/hooks';

/** The signed-in customer's record, ledger and dues (the customer id comes from GET /api/customers/me). */
export function useMyAccount() {
  const customer = useMyCustomer();
  const id = customer.data?.customerId;
  const ledger = useLedger(id);
  const dues = useDues(id);
  return { customer, ledger, dues };
}
