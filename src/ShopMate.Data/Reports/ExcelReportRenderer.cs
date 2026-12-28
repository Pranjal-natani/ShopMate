using ClosedXML.Excel;

using ShopMate.Business.Reports;

namespace ShopMate.Data.Reports;

/// <summary>
/// Excel (.xlsx) export (ClosedXML, MIT). A Summary sheet with report information and totals, then one sheet per
/// report. Amounts and counts are numeric cells and dates are date cells, so the workbook can be calculated on.
/// </summary>
public sealed class ExcelReportRenderer : IReportRenderer
{
    private const string DateFormat = "yyyy-mm-dd";

    public ReportFormat Format => ReportFormat.Xlsx;

    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public string FileExtension => "xlsx";

    public byte[] Render(ReportBundle bundle, ReportKind kind)
    {
        using XLWorkbook workbook = new();
        AddSummarySheet(workbook, bundle, kind);
        foreach (ReportSection section in ReportLayout.Sections(bundle, kind))
        {
            AddSectionSheet(workbook, section);
        }

        using MemoryStream stream = new();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void AddSummarySheet(XLWorkbook workbook, ReportBundle bundle, ReportKind kind)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Summary");
        int row = 1;
        foreach (SummaryLine line in ReportLayout.Header(bundle, kind))
        {
            sheet.Cell(row, 1).Value = line.Label;
            sheet.Cell(row, 1).Style.Font.Bold = true;
            Write(sheet.Cell(row, 2), line.Value, line.Kind);
            row++;
        }

        row++;
        sheet.Cell(row, 1).Value = "Totals";
        sheet.Cell(row, 1).Style.Font.Bold = true;
        sheet.Cell(row, 1).Style.Font.FontSize = 12;
        row++;
        foreach (SummaryLine line in ReportLayout.Summary(bundle))
        {
            sheet.Cell(row, 1).Value = line.Label;
            Write(sheet.Cell(row, 2), line.Value, line.Kind);
            row++;
        }

        sheet.Column(1).Width = 34;
        sheet.Column(2).Width = 48;
        sheet.Column(2).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
    }

    private static void AddSectionSheet(XLWorkbook workbook, ReportSection section)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add(section.SheetName);

        for (int c = 0; c < section.Columns.Count; c++)
        {
            IXLCell header = sheet.Cell(1, c + 1);
            header.Value = section.Columns[c].Header;
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8EEF7");
            header.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
        }

        int row = 2;
        foreach (object?[] values in section.Rows)
        {
            for (int c = 0; c < section.Columns.Count; c++)
            {
                Write(sheet.Cell(row, c + 1), values[c], section.Columns[c].Kind);
            }

            row++;
        }

        if (section.Rows.Count > 0)
        {
            sheet.Range(1, 1, row - 1, section.Columns.Count).SetAutoFilter();
        }

        foreach (object?[] totals in section.Totals)
        {
            for (int c = 0; c < section.Columns.Count; c++)
            {
                IXLCell cell = sheet.Cell(row, c + 1);
                Write(cell, totals[c], c == 0 ? ColumnKind.Text : section.Columns[c].Kind);
                cell.Style.Font.Bold = true;
                cell.Style.Border.TopBorder = XLBorderStyleValues.Thin;
            }

            row++;
        }

        sheet.SheetView.FreezeRows(1);
        sheet.Columns(1, section.Columns.Count).AdjustToContents();
    }

    private static void Write(IXLCell cell, object? value, ColumnKind kind)
    {
        switch (value)
        {
            case null:
                return;
            case decimal money:
                cell.Value = money;
                cell.Style.NumberFormat.Format = ReportLayout.MoneyFormat;
                break;
            case int number:
                cell.Value = number;
                cell.Style.NumberFormat.Format = "0";
                break;
            case DateOnly date:
                cell.Value = date.ToDateTime(TimeOnly.MinValue);
                cell.Style.NumberFormat.Format = DateFormat;
                break;
            default:
                cell.Value = ReportLayout.Format(value, kind);
                break;
        }
    }
}
