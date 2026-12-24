namespace UserManagement.Infrastructure.Persistence.Csv;

internal static class CsvRowFormat
{
  internal static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

  /// <summary>
  /// Splits the specified string into an array of lines, removing any empty entries.
  /// </summary>
  /// <param name="content">The string to split into lines. Can contain line breaks using either '\n' or '\r\n'.</param>
  /// <returns>An array of strings, each representing a non-empty line from the input. The array is empty if the input contains no
  /// non-empty lines.</returns>
  internal static string[] Lines(string content)
      => content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

  internal static string NormalizeCell(string s) => s.Trim();

  // Validate the raw wire representation before applying the reader's canonical values.
  internal static T NormalizeRecord<T>(ICsvSerializer<T> serializer, T record)
    => serializer.Deserialize(serializer.SerializeLine(record)).Single();

  internal static string JoinRow(string delimiter, params string[] cells)
  {
    foreach (var cell in cells)
    {
      if (cell is null || cell.Contains(delimiter, StringComparison.Ordinal) || cell.IndexOfAny(['\r', '\n']) >= 0)
        throw new FormatException("A value contains a delimiter or line break unsupported by FileDb CSV.");
    }

    var row = string.Join(delimiter, cells);
    if (delimiter.Length > 1 && !row.Split(delimiter).SequenceEqual(cells))
      throw new FormatException("A value overlaps the configured FileDb CSV delimiter.");

    return row + "\n";
  }
}
