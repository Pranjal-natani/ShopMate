import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { toast } from 'sonner';
import { InlineAlert } from '@/components/feedback/States';
import { FormField } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Input, Textarea } from '@/components/ui/input';
import { useInitializeShop, useUpdateShop } from '@/features/shop/hooks';
import { PHONE_MAX_LENGTH } from '@/schemas/common';
import { shopSchema, type ShopForm } from '@/schemas/forms';
import type { ShopResponse } from '@/types/api';
import { applyServerError } from '@/utils/formErrors';

/** Saves the shop details: initializes the shop when `shop` is not given, otherwise edits it. */
export function ShopDetailsForm({ shop, onDone, onCancel }: { shop?: ShopResponse; onDone?: () => void; onCancel?: () => void }) {
  const initialize = useInitializeShop();
  const update = useUpdateShop();
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<ShopForm>({
    resolver: zodResolver(shopSchema),
    defaultValues: { name: shop?.name ?? '', address: shop?.address ?? '', phone: shop?.phone ?? '' },
  });
  const errors = form.formState.errors;

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    const request = { name: values.name, address: values.address || null, phone: values.phone || null };
    try {
      if (shop) {
        await update.mutateAsync(request);
        toast.success('Shop details updated');
      } else {
        const created = await initialize.mutateAsync(request);
        toast.success('Shop details saved', { description: `${created.name} is ready. Next, create the Shopkeeper account.` });
      }
      onDone?.();
    } catch (error) {
      setFailure(applyServerError(error, form.setError, { name: /name/i, address: /address/i, phone: /phone/i }));
    }
  });

  return (
    <form onSubmit={submit} className="space-y-4" noValidate>
      {failure && <InlineAlert variant="danger">{failure}</InlineAlert>}
      <FormField id="shop-name" label="Shop name" required error={errors.name?.message}>
        <Input id="shop-name" {...form.register('name')} aria-invalid={!!errors.name} placeholder="e.g. Sharma General Store" />
      </FormField>
      <FormField id="shop-address" label="Address" error={errors.address?.message}>
        <Textarea id="shop-address" rows={3} {...form.register('address')} aria-invalid={!!errors.address} />
      </FormField>
      <FormField id="shop-phone" label="Phone" error={errors.phone?.message} hint="10 to 15 digits, optionally starting with +.">
        <Input id="shop-phone" type="tel" inputMode="tel" maxLength={PHONE_MAX_LENGTH} {...form.register('phone')} aria-invalid={!!errors.phone} />
      </FormField>
      <div className="flex flex-col-reverse gap-2 pt-2 sm:flex-row sm:justify-end">
        {onCancel && (
          <Button type="button" variant="outline" onClick={onCancel} disabled={form.formState.isSubmitting}>
            Cancel
          </Button>
        )}
        <Button type="submit" loading={form.formState.isSubmitting}>
          {shop ? 'Save changes' : 'Save shop details'}
        </Button>
      </div>
    </form>
  );
}
