import { FileSpreadsheet, FileText } from 'lucide-react';
import { useState } from 'react';
import { toast } from 'sonner';
import { Button } from '@/components/ui/button';
import { reportService } from '@/services/reportService';
import type { DateRange, ReportFormat, ReportKind } from '@/types/api';
import { saveBlob } from '@/utils/download';
import { errorMessage } from '@/utils/errors';

/** Downloads a report file from GET /api/reports/export with the Bearer header. */
export function ExportButtons({ report, range }: { report: ReportKind; range: DateRange }) {
  const [busy, setBusy] = useState<ReportFormat | null>(null);

  const run = async (format: ReportFormat) => {
    setBusy(format);
    try {
      const file = await reportService.export(format, report, range);
      saveBlob(file.blob, file.fileName);
      toast.success('Report downloaded', { description: file.fileName });
    } catch (error) {
      toast.error('Download failed', { description: errorMessage(error) });
    } finally {
      setBusy(null);
    }
  };

  return (
    <div className="flex flex-wrap gap-2">
      <Button variant="outline" onClick={() => run('pdf')} loading={busy === 'pdf'} disabled={busy !== null}>
        {busy !== 'pdf' && <FileText className="text-red-600" />} Export PDF
      </Button>
      <Button variant="outline" onClick={() => run('xlsx')} loading={busy === 'xlsx'} disabled={busy !== null}>
        {busy !== 'xlsx' && <FileSpreadsheet className="text-emerald-600" />} Export Excel
      </Button>
    </div>
  );
}
