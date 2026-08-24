using ClosedXML.Excel;
using System.Text;

namespace LocalPrivateAIChat.Services.Extractors;

public class ExcelExtractor : IDocumentExtractor
{
    public bool CanHandle(string extension)
    {
        return extension.Equals(".xlsx",
            StringComparison.OrdinalIgnoreCase);
    }

    public Task<string> ExtractText(string filePath)
    {
        var sb = new StringBuilder();

        using var workbook =
            new XLWorkbook(filePath);

        foreach (var sheet in workbook.Worksheets)
        {
            sb.AppendLine($"Worksheet: {sheet.Name}");

            foreach (var row in sheet.RowsUsed())
            {
                foreach (var cell in row.CellsUsed())
                {
                    sb.Append(cell.GetValue<string>());
                    sb.Append(" ");
                }

                sb.AppendLine();
            }
        }

        return Task.FromResult(sb.ToString());
    }
}