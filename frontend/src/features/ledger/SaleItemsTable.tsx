import { Table, TableBody, TableCell, TableFooter, TableHead, TableHeader, TableRow } from '@/components/ui/table';
import type { SaleItemResponse } from '@/types/api';
import { formatMoney, formatQuantity, unitLabel } from '@/utils/format';

/** Item snapshots of a recorded sale (name, unit and price as at the time of sale). */
export function SaleItemsTable({ items, total }: { items: SaleItemResponse[]; total?: number }) {
  return (
    <Table>
      <TableHeader>
        <TableRow className="hover:bg-transparent">
          <TableHead>Product</TableHead>
          <TableHead className="text-right">Quantity</TableHead>
          <TableHead className="text-right">Unit price</TableHead>
          <TableHead className="text-right">Line total</TableHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {items.map((item, index) => (
          <TableRow key={`${item.productId}-${index}`}>
            <TableCell className="font-medium whitespace-normal">{item.productName}</TableCell>
            <TableCell className="tabular text-right">{formatQuantity(item.quantity, item.unit)}</TableCell>
            <TableCell className="tabular text-right">
              {formatMoney(item.unitPrice)} <span className="text-xs text-muted-foreground">/ {unitLabel(item.unit)}</span>
            </TableCell>
            <TableCell className="tabular text-right font-medium">{formatMoney(item.lineTotal)}</TableCell>
          </TableRow>
        ))}
      </TableBody>
      {total !== undefined && (
        <TableFooter>
          <TableRow className="hover:bg-transparent">
            <TableCell colSpan={3} className="text-right">
              Total
            </TableCell>
            <TableCell className="tabular text-right font-semibold">{formatMoney(total)}</TableCell>
          </TableRow>
        </TableFooter>
      )}
    </Table>
  );
}
