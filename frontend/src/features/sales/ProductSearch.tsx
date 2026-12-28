import { PackageSearch, Plus } from 'lucide-react';
import { useState } from 'react';
import { SearchInput } from '@/components/common/SearchInput';
import { ErrorState, InlineAlert } from '@/components/feedback/States';
import { Button } from '@/components/ui/button';
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card';
import { Skeleton } from '@/components/ui/skeleton';
import { useActiveProducts } from '@/features/products/hooks';
import { MAX_SALE_LINES } from '@/features/sales/cart';
import { useDebouncedValue } from '@/hooks/useDebouncedValue';
import type { ProductResponse } from '@/types/api';
import { formatMoney, unitLabel } from '@/utils/format';

/** Search the active products and add them to the sale. Used when recording and when correcting a sale. */
export function ProductSearch({ onAdd, inCart, full }: { onAdd: (product: ProductResponse) => void; inCart: Set<number>; full: boolean }) {
  const [search, setSearch] = useState('');
  const debounced = useDebouncedValue(search.trim(), 250);
  const query = useActiveProducts(debounced);
  const products = query.data ?? [];

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <PackageSearch className="size-4 text-primary" /> Add products
        </CardTitle>
        <CardDescription>Search for a product and add it to the sale. Prices are the current selling prices.</CardDescription>
      </CardHeader>
      <CardContent className="space-y-3">
        <SearchInput value={search} onChange={setSearch} placeholder="Search products" className="sm:max-w-none" label="Search products" />
        {full && (
          <InlineAlert variant="warning">
            This sale has the maximum of {MAX_SALE_LINES} products. Record it and start another sale for more items.
          </InlineAlert>
        )}
        <div className="max-h-64 overflow-y-auto rounded-lg border">
          {query.isPending ? (
            <div className="space-y-2 p-3">
              <Skeleton className="h-10" />
              <Skeleton className="h-10" />
              <Skeleton className="h-10" />
            </div>
          ) : query.isError ? (
            <ErrorState error={query.error} onRetry={() => query.refetch()} className="py-6" />
          ) : products.length === 0 ? (
            <p className="px-4 py-6 text-center text-sm text-muted-foreground">{debounced ? 'No products match your search.' : 'There are no products yet. The Shopkeeper adds products first.'}</p>
          ) : (
            <ul>
              {products.map((product) => {
                const added = inCart.has(product.productId);
                return (
                  <li key={product.productId} className="flex items-center justify-between gap-3 border-b px-4 py-2.5 last:border-0">
                    <div className="min-w-0">
                      <p className="truncate text-sm font-medium">{product.name}</p>
                      <p className="tabular text-xs text-muted-foreground">
                        {formatMoney(product.sellingPrice)} per {unitLabel(product.unit)}
                      </p>
                    </div>
                    <Button size="sm" variant={added ? 'secondary' : 'outline'} disabled={added || full} onClick={() => onAdd(product)} aria-label={`Add ${product.name}`}>
                      {added ? (
                        'Added'
                      ) : (
                        <>
                          <Plus /> Add
                        </>
                      )}
                    </Button>
                  </li>
                );
              })}
            </ul>
          )}
        </div>
      </CardContent>
    </Card>
  );
}
