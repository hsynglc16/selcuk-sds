namespace SelcukSDS.Api.Services.Reports;

/// <summary>Format-independent report. JSON (printable page → PDF), Word and Excel are rendered from the same
/// instance, so downloaded values always equal the on-screen values (yönerge §5, §8.9).</summary>
public sealed record ReportDocument(
    string Title,
    IReadOnlyList<ReportField> Header,
    IReadOnlyList<ReportSection> Sections,
    string FileBaseName,
    IReadOnlyList<ReportSigner>? Signers = null);

public sealed record ReportField(string Label, string Value);

public sealed record ReportTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows);

public sealed record ReportSection(
    string Heading,
    IReadOnlyList<string>? Paragraphs = null,
    IReadOnlyList<ReportField>? Fields = null,
    ReportTable? Table = null);

/// <summary>Hand-signature line printed at the end of every report: role, academic title, name; date and signature stay blank.</summary>
public sealed record ReportSigner(string Role, string? Title, string FullName);
