using ClosedXML.Excel;

using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace ShopMate.Tests;

/// <summary>Opens exported files the way a user's viewer would, to check structure and content.</summary>
internal static class ReportFileReader
{
    /// <summary>All words of all pages, separated by single spaces. Throws if the bytes are not a valid PDF.</summary>
    public static (int Pages, string Text) ReadPdf(byte[] content)
    {
        Assert.True(content.Length > 4 && content[0] == '%' && content[1] == 'P' && content[2] == 'D' && content[3] == 'F', "Not a PDF file.");
        using PdfDocument document = PdfDocument.Open(content);
        string text = string.Join(" ", document.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
        return (document.NumberOfPages, text);
    }

    /// <summary>Opens an .xlsx workbook. Throws if the bytes are not a valid Excel OOXML package.</summary>
    public static XLWorkbook ReadExcel(byte[] content)
    {
        Assert.True(content.Length > 2 && content[0] == 'P' && content[1] == 'K', "Not a ZIP/OOXML package.");
        return new XLWorkbook(new MemoryStream(content));
    }

    /// <summary>Row index of the first row whose first cell starts with <paramref name="label"/>.</summary>
    public static int FindRow(IXLWorksheet sheet, string label)
    {
        return sheet.RowsUsed().First(r => r.Cell(1).GetString().StartsWith(label, StringComparison.Ordinal)).RowNumber();
    }

    public static decimal Money(IXLCell cell)
    {
        Assert.Equal(XLDataType.Number, cell.DataType);
        return (decimal)cell.GetDouble();
    }

    public static IEnumerable<string> Words(Page page)
    {
        return page.GetWords().Select(w => w.Text);
    }
}
