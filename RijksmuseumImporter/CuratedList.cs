using System.Text;

namespace RijksmuseumImporter
{
    /// <summary> A curated list of items: a .csv with a header row, a PersistentURL column and,
    /// optionally, a CatalogTitle column. Its other columns (such as the exhibit page an item is
    /// for) are only carried into the manifest, beside the BibID each row was given. </summary>
    public class CuratedList
    {
        private readonly List<string> _headers;
        private readonly List<List<string>> _rows;
        private readonly int _urlColumn;
        private readonly int _titleColumn;
        private readonly Dictionary<string, (string BibId, string Vid)> _assigned = new(StringComparer.OrdinalIgnoreCase);

        private CuratedList(List<List<string>> lines)
        {
            if (lines.Count == 0)
                throw new InvalidOperationException("The list is empty.");

            _headers = lines[0];
            _rows = lines.Skip(1).Where(row => row.Any(value => value.Trim().Length > 0)).ToList();
            _urlColumn = Column("PersistentURL");
            _titleColumn = Column("CatalogTitle");
            if (_urlColumn < 0)
                throw new InvalidOperationException("The list has no PersistentURL column.");
        }

        public List<string> Identifiers => _rows.Select(row => Value(row, _urlColumn)).Where(url => url.Length > 0).ToList();

        public static CuratedList Read(string path) => new(Parse(File.ReadAllText(path)));

        public string? Title(string identifier)
        {
            List<string>? row = _rows.FirstOrDefault(r => string.Equals(Value(r, _urlColumn), identifier, StringComparison.OrdinalIgnoreCase));
            string title = row == null ? string.Empty : Value(row, _titleColumn);
            return title.Length > 0 ? title : null;
        }

        public void Assigned(string identifier, string bibId, string vid) => _assigned[identifier] = (bibId, vid);

        public void Write_Manifest(string path)
        {
            var output = new StringBuilder();
            output.AppendLine(string.Join(',', new[] { "BibID", "VID" }.Concat(_headers).Select(Quote)));
            foreach (List<string> row in _rows)
            {
                (string bibId, string vid) = _assigned.TryGetValue(Value(row, _urlColumn), out var ids) ? ids : (string.Empty, string.Empty);
                output.AppendLine(string.Join(',', new[] { bibId, vid }.Concat(row).Select(Quote)));
            }
            File.WriteAllText(path, output.ToString(), new UTF8Encoding(true));
        }

        private int Column(string name) => _headers.FindIndex(h => string.Equals(h.Trim(), name, StringComparison.OrdinalIgnoreCase));

        private static string Value(List<string> row, int column) => column >= 0 && column < row.Count ? row[column].Trim() : string.Empty;

        private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

        private static List<List<string>> Parse(string text)
        {
            var lines = new List<List<string>>();
            var row = new List<string>();
            var value = new StringBuilder();
            bool quoted = false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c != '"') value.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { value.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c == ',') { row.Add(value.ToString()); value.Clear(); }
                else if (c == '\n') { row.Add(value.ToString()); value.Clear(); lines.Add(row); row = new List<string>(); }
                else if (c != '\r') value.Append(c);
            }

            if (value.Length > 0 || row.Count > 0)
            {
                row.Add(value.ToString());
                lines.Add(row);
            }

            return lines;
        }
    }
}
