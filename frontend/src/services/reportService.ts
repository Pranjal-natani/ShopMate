import { cleanParams, download, get } from '@/services/apiClient';
import type { DateRange, ReportBundle, ReportFormat, ReportKind } from '@/types/api';

// The dashboard and reports use GET /api/reports/details, whose `summary` equals GET /api/reports/summary for
// the same range; a separate summary call would only add a request.

export const reportService = {
  details: (range: DateRange) => get<ReportBundle>('/api/reports/details', { params: cleanParams(range) }),
  export: (format: ReportFormat, report: ReportKind, range: DateRange) =>
    download('/api/reports/export', { format, report, from: range.from, to: range.to }, `ShopMate_${report}.${format}`),
};
