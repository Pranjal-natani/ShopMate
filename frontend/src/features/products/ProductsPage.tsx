import { PackageX, Pencil, Plus } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { PageHeader } from '@/components/common/PageHeader';
import { SearchInput } from '@/components/common/SearchInput';
import { DataTable } from '@/components/tables/DataTable';
import { Button } from '@/components/ui/button';
import { Card } from '@/components/ui/card';
import { ProductFormDialog } from '@/features/products/ProductFormDialog';
import { useActiveProducts, useDeactivateProduct } from '@/features/products/hooks';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import type { ProductResponse } from '@/types/api';
import { errorMessage } from '@/utils/errors';
import { formatDateTime, formatMoney, UNIT_NAMES } from '@/utils/format';

export default function ProductsPage({ basePath, canManage }: { basePath: string; canManage: boolean }) {
  const [search, setSearch] = useState('');
  const debounced = useDebouncedValue(search.trim(), 300);
  const query = useActiveProducts(debounced);
  const deactivate = useDeactivateProduct();
  const [editing, setEditing] = useState<ProductResponse | null>(null);
  const [formOpen, setFormOpen] = useState(false);
  const [toDeactivate, setToDeactivate] = useState<ProductResponse | null>(null);

  const confirmDeactivate = async () => {
    if (!toDeactivate) return;
    try {
      await deactivate.mutateAsync(toDeactivate.productId);
      toast.success('Product deactivated', { description: `${toDeactivate.name} can no longer be sold. Past sales keep it.` });
      setToDeactivate(null);
    } catch (error) {
      toast.error(errorMessage(error));
    }
  };

  return (
    <>
      <PageHeader
        title="Products"
        description={canManage ? 'Products you sell on credit. Deactivated products no longer appear here or in new sales.' : 'Products and current selling prices.'}
        breadcrumbs={[{ label: 'Dashboard', to: basePath }, { label: 'Products' }]}
        actions={
          canManage && (
            <Button
              onClick={() => {
                setEditing(null);
                setFormOpen(true);
              }}
            >
              <Plus /> Add product
            </Button>
          )
        }
      />
      <Card>
        <div className="flex flex-col gap-3 border-b p-4 sm:flex-row sm:items-center sm:justify-between">
          <SearchInput value={search} onChange={setSearch} placeholder="Search products" label="Search products" />
          {query.data && <p className="text-sm text-muted-foreground">{query.data.length} active product{query.data.length === 1 ? '' : 's'}</p>}
        </div>
        <DataTable
          rows={query.data}
          rowKey={(product) => product.productId}
          isLoading={query.isPending}
          error={query.error}
          onRetry={() => query.refetch()}
          emptyTitle={debounced ? 'No products match this search' : 'No products yet'}
          emptyDescription={!debounced && canManage ? 'Add the products you sell on credit.' : undefined}
          columns={[
            { key: 'name', header: 'Product', cell: (product) => <span className="font-medium">{product.name}</span> },
            { key: 'unit', header: 'Unit', cell: (product) => UNIT_NAMES[product.unit] },
            { key: 'price', header: 'Selling price', align: 'right', cell: (product) => <span className="font-medium">{formatMoney(product.sellingPrice)}</span> },
            { key: 'updated', header: 'Last changed', hideOnMobile: true, cell: (product) => <span className="text-muted-foreground">{formatDateTime(product.updatedAt ?? product.createdAt)}</span> },
            ...(canManage
              ? [
                  {
                    key: 'actions',
                    header: <span className="sr-only">Actions</span>,
                    align: 'right' as const,
                    cell: (product: ProductResponse) => (
                      <div className="flex justify-end gap-1">
                        <Button
                          variant="ghost"
                          size="sm"
                          onClick={() => {
                            setEditing(product);
                            setFormOpen(true);
                          }}
                          aria-label={`Edit ${product.name}`}
                        >
                          <Pencil /> Edit
                        </Button>
                        <Button variant="ghost" size="sm" className="text-destructive hover:text-destructive" onClick={() => setToDeactivate(product)} aria-label={`Deactivate ${product.name}`}>
                          <PackageX /> Deactivate
                        </Button>
                      </div>
                    ),
                  },
                ]
              : []),
          ]}
        />
      </Card>
      {canManage && (
        <>
          <ProductFormDialog product={editing} open={formOpen} onOpenChange={setFormOpen} />
          <ConfirmDialog
            open={toDeactivate !== null}
            onOpenChange={(open) => !open && setToDeactivate(null)}
            title="Deactivate product?"
            description={
              <>
                <strong>{toDeactivate?.name}</strong> will no longer be available for new sales. Recorded sales keep it. This cannot be undone; add the product again
                if you need it later.
              </>
            }
            confirmLabel="Deactivate"
            destructive
            loading={deactivate.isPending}
            onConfirm={confirmDeactivate}
          />
        </>
      )}
    </>
  );
}
