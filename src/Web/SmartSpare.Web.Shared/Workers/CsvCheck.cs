using System.Text;

namespace SmartSpare.Web.Client.Workers;

/// <summary>One finding of the local check, by the file's line number (1 is the header).</summary>
/// <param name="Line">The line where the record starts.</param>
/// <param name="Code">
/// <c>FieldCount</c> (Expected fields, Actual found), <c>UnclosedQuote</c>, <c>EmptyCode</c> or <c>DuplicateCode</c>
/// (Actual is the line of the first occurrence).
/// </param>
public sealed record CsvCheckIssue(int Line, string Code, int Expected = 0, int Actual = 0);

/// <summary>What the local check found in a catalogue CSV file before it is sent (#586).</summary>
/// <param name="Rows">Data rows (records after the header).</param>
/// <param name="Header">The header's columns.</param>
/// <param name="Delimiter">The separator, chosen as the server chooses it: <c>;</c> when the header has more of them than commas.</param>
/// <param name="Issues">At most <see cref="CsvCheck.MaxIssues"/> findings, by line.</param>
/// <param name="IssueCount">Every finding, also those not listed.</param>
/// <param name="Blocking">Whether the server could not read the file at all (an unclosed quote) or would refuse its size.</param>
public sealed record CsvCheckResult(int Rows, IReadOnlyList<string> Header, string Delimiter, IReadOnlyList<CsvCheckIssue> Issues, int IssueCount, bool Blocking);

/// <summary>
/// The structure of a catalogue CSV file, checked in the browser before it is uploaded (#586, ADR 0037): records and fields
/// as RFC 4180 reads them (quotes, doubled quotes, line breaks inside quotes), the same delimiter rule as the server
/// (<c>CsvFile</c>), a field count per record equal to the header's, a non-empty and unique first column (the code). The
/// server's dry run stays the authority on the content; this check answers at once, in a Web Worker, for files of up to
/// 50,000 rows.
/// </summary>
public static class CsvCheck
{
    /// <summary>How many findings are listed; the rest are counted.</summary>
    public const int MaxIssues = 200;

    public static CsvCheckResult Check(string text, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(text);
        var content = text.StartsWith('﻿') ? text[1..] : text;
        var firstLineEnd = content.IndexOfAny(['\r', '\n']);
        var headerLine = firstLineEnd < 0 ? content : content[..firstLineEnd];
        var delimiter = headerLine.Count(c => c == ';') > headerLine.Count(c => c == ',') ? ';' : ',';

        var issues = new List<CsvCheckIssue>();
        var issueCount = 0;
        void Add(CsvCheckIssue issue)
        {
            issueCount++;
            if (issues.Count < MaxIssues)
            {
                issues.Add(issue);
            }
        }

        List<string>? header = null;
        var codes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var rows = 0;
        var line = 1;
        var recordLine = 1;
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var atFieldStart = true;

        void EndRecord()
        {
            fields.Add(field.ToString());
            field.Clear();
            if (fields.Count == 1 && fields[0].Length == 0)
            {
                fields.Clear();
                return;   // an empty line, which the server skips too
            }

            if (header is null)
            {
                header = [.. fields.Select(f => f.Trim())];
            }
            else
            {
                rows++;
                if (fields.Count != header.Count)
                {
                    Add(new CsvCheckIssue(recordLine, "FieldCount", header.Count, fields.Count));
                }

                var code = fields[0].Trim();
                if (code.Length == 0)
                {
                    Add(new CsvCheckIssue(recordLine, "EmptyCode"));
                }
                else if (!codes.TryAdd(code, recordLine))
                {
                    Add(new CsvCheckIssue(recordLine, "DuplicateCode", 0, codes[code]));
                }
            }

            fields.Clear();
        }

        var i = 0;
        while (i < content.Length)
        {
            var c = content[i++];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i < content.Length && content[i] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    if (c == '\n')
                    {
                        line++;
                    }

                    field.Append(c);
                }

                continue;
            }

            if (c == '"' && atFieldStart)
            {
                quoted = true;
                atFieldStart = false;
            }
            else if (c == delimiter)
            {
                fields.Add(field.ToString());
                field.Clear();
                atFieldStart = true;
            }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i < content.Length && content[i] == '\n')
                {
                    i++;
                }

                EndRecord();
                line++;
                recordLine = line;
                atFieldStart = true;
            }
            else
            {
                field.Append(c);
                atFieldStart = false;
            }
        }

        var unclosed = quoted;
        if (unclosed)
        {
            Add(new CsvCheckIssue(recordLine, "UnclosedQuote"));
        }
        else if (field.Length > 0 || fields.Count > 0)
        {
            EndRecord();
        }

        return new CsvCheckResult(rows, header ?? [], delimiter.ToString(), issues, issueCount, unclosed || rows > maxRows);
    }
}
