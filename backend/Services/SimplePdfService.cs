using System.Text;

namespace Bakery.Api.Services;

/// <summary>
/// Small dependency-free PDF writer for text-only run/batch reports.
/// It is intentionally simple: one standard Helvetica font and one or more A4 pages.
/// This avoids external native tools and keeps the export stable in Docker.
/// </summary>
public static class SimplePdfService
{
    public static byte[] CreateTextPdf(string title, IEnumerable<string> rawLines)
    {
        var safeLines = new List<string> { title };
        safeLines.AddRange(rawLines.Select(NormalizeText));

        const int linesPerPage = 48;
        var pages = safeLines
            .Select((line, index) => new { line, index })
            .GroupBy(x => x.index / linesPerPage)
            .Select(g => g.Select(x => x.line).ToList())
            .ToList();

        if (pages.Count == 0) pages.Add(new List<string> { title });

        var objects = new List<string>();
        var catalogId = 1;
        var pagesId = 2;
        var fontId = 3;
        var pageObjectIds = new List<int>();

        // Reserve catalog, pages, font. Page/content objects start at 4.
        objects.Add(string.Empty);
        objects.Add(string.Empty);
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        var nextId = 4;
        foreach (var pageLines in pages)
        {
            var pageId = nextId++;
            var contentId = nextId++;
            pageObjectIds.Add(pageId);

            var content = BuildContent(pageLines);
            var contentObject = $"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n{content}\nendstream";
            var pageObject = $"<< /Type /Page /Parent {pagesId} 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {fontId} 0 R >> >> /Contents {contentId} 0 R >>";

            objects.Add(pageObject);
            objects.Add(contentObject);
        }

        objects[catalogId - 1] = $"<< /Type /Catalog /Pages {pagesId} 0 R >>";
        objects[pagesId - 1] = $"<< /Type /Pages /Kids [{string.Join(" ", pageObjectIds.Select(id => $"{id} 0 R"))}] /Count {pageObjectIds.Count} >>";

        var sb = new StringBuilder();
        sb.Append("%PDF-1.4\n");
        var offsets = new List<int> { 0 };

        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(sb.ToString()));
            sb.Append(i + 1).Append(" 0 obj\n");
            sb.Append(objects[i]).Append("\nendobj\n");
        }

        var xrefStart = Encoding.ASCII.GetByteCount(sb.ToString());
        sb.Append("xref\n");
        sb.Append("0 ").Append(objects.Count + 1).Append("\n");
        sb.Append("0000000000 65535 f \n");
        for (var i = 1; i <= objects.Count; i++)
            sb.Append(offsets[i].ToString("D10")).Append(" 00000 n \n");

        sb.Append("trailer\n");
        sb.Append($"<< /Size {objects.Count + 1} /Root {catalogId} 0 R >>\n");
        sb.Append("startxref\n");
        sb.Append(xrefStart).Append("\n%%EOF\n");

        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    private static string BuildContent(IReadOnlyList<string> lines)
    {
        var sb = new StringBuilder();
        sb.Append("BT\n");
        sb.Append("/F1 10 Tf\n");
        sb.Append("40 802 Td\n");
        sb.Append("14 TL\n");
        foreach (var line in lines)
        {
            sb.Append('(').Append(Escape(line)).Append(") Tj\nT*\n");
        }
        sb.Append("ET");
        return sb.ToString();
    }

    private static string Escape(string value)
        => value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    private static string NormalizeText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return " ";
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch == '€') sb.Append("EUR");
            else if (ch >= 32 && ch <= 126) sb.Append(ch);
            else sb.Append(' ');
        }
        return sb.ToString();
    }
}
