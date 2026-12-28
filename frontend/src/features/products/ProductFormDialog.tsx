import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { toast } from 'sonner';
import { InlineAlert } from '@/components/feedback/States';
import { FormField, MoneyInput } from '@/components/forms/FormField';
import { Button } from '@/components/ui/button';
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from '@/components/ui/dialog';
import { Input, NativeSelect } from '@/components/ui/input';
import { useCreateProduct, useUpdateProduct } from '@/features/products/hooks';
import { productSchema, type ProductForm } from '@/schemas/forms';
import { MEASUREMENT_UNITS, type MeasurementUnit, type ProductResponse } from '@/types/api';
import { UNIT_NAMES } from '@/utils/format';
import { applyServerError } from '@/utils/formErrors';

export function ProductFormDialog({ product, open, onOpenChange }: { product: ProductResponse | null; open: boolean; onOpenChange: (open: boolean) => void }) {
  const create = useCreateProduct();
  const update = useUpdateProduct();
  const [failure, setFailure] = useState<string | null>(null);
  const form = useForm<ProductForm>({
    resolver: zodResolver(productSchema),
    values: product ? { name: product.name, sellingPrice: product.sellingPrice.toFixed(2), unit: product.unit } : { name: '', sellingPrice: '', unit: 'PIECE' },
  });
  const errors = form.formState.errors;

  const close = (next: boolean) => {
    if (form.formState.isSubmitting) return;
    if (!next) setFailure(null);
    onOpenChange(next);
  };

  const submit = form.handleSubmit(async (values) => {
    setFailure(null);
    const request = { name: values.name, sellingPrice: Number(values.sellingPrice), unit: values.unit as MeasurementUnit };
    try {
      if (product) {
        await update.mutateAsync({ id: product.productId, request });
        toast.success('Product updated', { description: 'New sales use the new price; recorded sales keep theirs.' });
      } else {
        await create.mutateAsync(request);
        toast.success('Product added', { description: `${request.name} can now be sold.` });
      }
      form.reset();
      onOpenChange(false);
    } catch (error) {
      setFailure(applyServerError(error, form.setError, { name: /name|already exists/i, sellingPrice: /price/i, unit: /unit/i }));
    }
  });

  return (
    <Dialog open={open} onOpenChange={close}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{product ? 'Edit product' : 'Add product'}</DialogTitle>
          <DialogDescription>Selling price is per unit of measurement.</DialogDescription>
        </DialogHeader>
        <form onSubmit={submit} className="space-y-4" noValidate>
          {failure && <InlineAlert variant="danger">{failure}</InlineAlert>}
          <FormField id="p-name" label="Product name" required error={errors.name?.message}>
            <Input id="p-name" {...form.register('name')} aria-invalid={!!errors.name} placeholder="e.g. Basmati rice" />
          </FormField>
          <div className="grid gap-4 sm:grid-cols-2">
            <FormField id="p-unit" label="Unit" required error={errors.unit?.message}>
              <NativeSelect id="p-unit" {...form.register('unit')} aria-invalid={!!errors.unit}>
                {MEASUREMENT_UNITS.map((unit) => (
                  <option key={unit} value={unit}>
                    {UNIT_NAMES[unit]}
                  </option>
                ))}
              </NativeSelect>
            </FormField>
            <FormField id="p-price" label="Selling price" required error={errors.sellingPrice?.message}>
              <MoneyInput id="p-price" placeholder="0.00" {...form.register('sellingPrice')} aria-invalid={!!errors.sellingPrice} />
            </FormField>
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={() => close(false)} disabled={form.formState.isSubmitting}>
              Cancel
            </Button>
            <Button type="submit" loading={form.formState.isSubmitting}>
              {product ? 'Save changes' : 'Add product'}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
