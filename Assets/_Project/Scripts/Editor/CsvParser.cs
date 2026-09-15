using System.Collections.Generic;
using System.Text;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Minimal RFC4180-ish CSV parser: quoted fields, commas inside quotes,
    /// "" escaping. Skips blank lines and '#'-prefixed comment lines (UE
    /// archive §9.6 convention carried over). First returned row is the
    /// header. Pure static — unit-testable without touching disk
    /// (static-data-pipeline spec §4.2).
    /// </summary>
    public static class CsvParser
    {
        public static List<string[]> Parse(string text)
        {
            var rows = new List<string[]>();
            if (string.IsNullOrEmpty(text)) return rows;

            var fields = new List<string>();
            var field = new StringBuilder();
            bool inQuotes = false;
            int i = 0, len = text.Length;

            while (i < len)
            {
                char c = text[i];

                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < len && text[i + 1] == '"')
                        {
                            field.Append('"');
                            i += 2;
                        }
                        else
                        {
                            inQuotes = false;
                            i++;
                        }
                    }
                    else
                    {
                        field.Append(c);
                        i++;
                    }
                    continue;
                }

                switch (c)
                {
                    case '"':
                        inQuotes = true;
                        i++;
                        break;
                    case ',':
                        fields.Add(field.ToString());
                        field.Clear();
                        i++;
                        break;
                    case '\r':
                        i++; // CRLF — the following \n closes the record
                        break;
                    case '\n':
                        fields.Add(field.ToString());
                        field.Clear();
                        EmitRow(rows, fields);
                        fields = new List<string>();
                        i++;
                        break;
                    default:
                        field.Append(c);
                        i++;
                        break;
                }
            }

            // Last line with no trailing newline.
            if (field.Length > 0 || fields.Count > 0)
            {
                fields.Add(field.ToString());
                EmitRow(rows, fields);
            }

            return rows;
        }

        private static void EmitRow(List<string[]> rows, List<string> fields)
        {
            if (fields.Count == 1 && fields[0].Length == 0) return;       // blank line
            if (fields.Count > 0 && fields[0].StartsWith("#")) return;    // comment line
            rows.Add(fields.ToArray());
        }
    }
}
