using System.Text;

namespace MovieApp.Application.Services.LibraryImports;

/// <summary>Minimal RFC 4180 reader: quoted fields, doubled quotes and line breaks inside quotes.</summary>
internal static class CsvReader
{
    public static IReadOnlyList<IReadOnlyList<string>> Read(string content, int maxRows)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var start = content.Length > 0 && content[0] == '﻿' ? 1 : 0;

        for (var index = start; index < content.Length; index++)
        {
            var current = content[index];

            if (quoted)
            {
                if (current != '"')
                {
                    field.Append(current);
                }
                else if (index + 1 < content.Length && content[index + 1] == '"')
                {
                    field.Append('"');
                    index++;
                }
                else
                {
                    quoted = false;
                }

                continue;
            }

            switch (current)
            {
                case '"' when field.Length == 0:
                    quoted = true;
                    break;
                case ',':
                    row.Add(field.ToString());
                    field.Clear();
                    break;
                case '\r':
                    break;
                case '\n':
                    EndRow();
                    if (rows.Count > maxRows)
                    {
                        return rows;
                    }

                    break;
                default:
                    field.Append(current);
                    break;
            }
        }

        EndRow();
        return rows;

        void EndRow()
        {
            if (row.Count == 0 && field.Length == 0)
            {
                return;
            }

            row.Add(field.ToString());
            field.Clear();
            rows.Add(row.ToArray());
            row.Clear();
        }
    }
}
