using System.Text;

namespace CloudFileManage;

/// <summary>Writes a CSV file as UTF-8 with BOM, so Excel opens it with the right letters.</summary>
public sealed class CsvWriter : IDisposable
{
    private readonly StreamWriter writer;

    public CsvWriter(string path, params string[] header)
    {
        writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Row(header);
    }

    public void Row(params string[] values)
    {
        writer.WriteLine(string.Join(",", values.Select(Escape)));
        writer.Flush();
    }

    public void Dispose() => writer.Dispose();

    private static string Escape(string value) =>
        value.IndexOfAny([',', '"', '\n', '\r']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
}
