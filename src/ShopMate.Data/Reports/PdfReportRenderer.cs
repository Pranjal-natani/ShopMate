using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

using ShopMate.Business.Reports;

namespace ShopMate.Data.Reports;

/// <summary>
/// PDF export (QuestPDF, Community license: free for businesses under USD 1M annual gross revenue).
/// A4 landscape, a header with shop, report, period and generation time, and page numbers.
/// </summary>
public sealed class PdfReportRenderer : IReportRenderer
{
    private static readonly string HeaderBackground = Colors.Grey.Lighten3;
    private static readonly string RuleColor = Colors.Grey.Lighten2;
    private static readonly string AccentColor = Colors.Blue.Darken3;

    static PdfReportRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public ReportFormat Format => ReportFormat.Pdf;

    public string ContentType => "application/pdf";

    public string FileExtension => "pdf";

    public byte[] Render(ReportBundle bundle, ReportKind kind)
    {
        return CreateDocument(bundle, kind).GeneratePdf();
    }

    /// <summary>The QuestPDF document behind <see cref="Render"/> (also usable to render page previews).</summary>
    public static IDocument CreateDocument(ReportBundle bundle, ReportKind kind)
    {
        IReadOnlyList<ReportSection> sections = ReportLayout.Sections(bundle, kind);

        return Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(28);
                page.DefaultTextStyle(text => text.FontSize(9));

                page.Header().Element(container => ComposeHeader(container, bundle, kind));
                page.Content().PaddingTop(10).Column(column =>
                {
                    column.Spacing(18);
                    if (kind == ReportKind.All)
                    {
                        column.Item().Element(container => ComposeSummary(container, bundle));
                    }

                    foreach (ReportSection section in sections)
                    {
                        column.Item().Element(container => ComposeSection(container, section));
                    }
                });
                page.Footer().AlignCenter().Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8).FontColor(Colors.Grey.Darken1));
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        });
    }

    private static void ComposeHeader(IContainer container, ReportBundle bundle, ReportKind kind)
    {
        container.BorderBottom(1).BorderColor(AccentColor).PaddingBottom(6).Row(row =>
        {
            row.RelativeItem().Column(column =>
            {
                column.Item().Text(bundle.ShopName ?? "ShopMate").FontSize(16).SemiBold().FontColor(AccentColor);
                column.Item().Text(ReportLayout.Title(kind)).FontSize(12).SemiBold();
            });
            row.RelativeItem().AlignRight().Column(column =>
            {
                column.Item().AlignRight().Text($"Period: {ReportLayout.Date(bundle.Summary.From)} to {ReportLayout.Date(bundle.Summary.To)}");
                column.Item().AlignRight().Text($"Balances as of: {ReportLayout.Date(bundle.Summary.AsOf)}");
                column.Item().AlignRight().Text(
                    $"Generated: {ReportLayout.GeneratedAtShopTime(bundle):yyyy-MM-dd HH:mm} ({bundle.TimeZoneId})");
            });
        });
    }

    private static void ComposeSummary(IContainer container, ReportBundle bundle)
    {
        container.Column(column =>
        {
            column.Item().Text("Summary").FontSize(12).SemiBold().FontColor(AccentColor);
            column.Item().PaddingTop(4).Width(330).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(2);
                    columns.RelativeColumn(1);
                });

                foreach (SummaryLine line in ReportLayout.Summary(bundle))
                {
                    table.Cell().BorderBottom(0.5f).BorderColor(RuleColor).Padding(3).Text(line.Label);
                    table.Cell().BorderBottom(0.5f).BorderColor(RuleColor).Padding(3).AlignRight()
                        .Text(ReportLayout.Format(line.Value, line.Kind)).SemiBold();
                }
            });
        });
    }

    private static void ComposeSection(IContainer container, ReportSection section)
    {
        container.Column(column =>
        {
            column.Item().Text(section.Title).FontSize(12).SemiBold().FontColor(AccentColor);
            column.Item().PaddingBottom(4).Text(section.Description).FontColor(Colors.Grey.Darken1);

            if (section.Rows.Count == 0)
            {
                column.Item().Text("No records.").Italic();
                return;
            }

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    foreach (ReportColumn reportColumn in section.Columns)
                    {
                        columns.RelativeColumn(reportColumn.Width);
                    }
                });

                table.Header(header =>
                {
                    foreach (ReportColumn reportColumn in section.Columns)
                    {
                        IContainer cell = header.Cell().Background(HeaderBackground).BorderBottom(1).Padding(4);
                        (IsNumeric(reportColumn) ? cell.AlignRight() : cell).Text(reportColumn.Header).SemiBold();
                    }
                });

                foreach (object?[] row in section.Rows)
                {
                    for (int i = 0; i < section.Columns.Count; i++)
                    {
                        IContainer cell = table.Cell().BorderBottom(0.5f).BorderColor(RuleColor).PaddingVertical(3).PaddingHorizontal(4);
                        (IsNumeric(section.Columns[i]) ? cell.AlignRight() : cell).Text(ReportLayout.Format(row[i], section.Columns[i].Kind));
                    }
                }

                foreach (object?[] totals in section.Totals)
                {
                    // The label ("Total (n sales)") spans the empty columns up to the first total figure.
                    int span = 1;
                    while (span < section.Columns.Count - 1 && totals[span] is null)
                    {
                        span++;
                    }

                    table.Cell().ColumnSpan((uint)span).BorderTop(1).PaddingVertical(3).PaddingHorizontal(4)
                        .Text(ReportLayout.Format(totals[0], ColumnKind.Text)).SemiBold();
                    for (int i = span; i < section.Columns.Count; i++)
                    {
                        IContainer cell = table.Cell().BorderTop(1).PaddingVertical(3).PaddingHorizontal(4);
                        (IsNumeric(section.Columns[i]) ? cell.AlignRight() : cell)
                            .Text(ReportLayout.Format(totals[i], section.Columns[i].Kind)).SemiBold();
                    }
                }
            });
        });
    }

    private static bool IsNumeric(ReportColumn column)
    {
        return column.Kind is ColumnKind.Money or ColumnKind.Integer;
    }
}
