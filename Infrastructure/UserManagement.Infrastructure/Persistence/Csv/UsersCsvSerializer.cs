namespace UserManagement.Infrastructure.Persistence.Csv;

internal class UsersCsvSerializer : ICsvSerializer<UserProfileRecord>
{
  private readonly string _delimiter;
  public UsersCsvSerializer(string delimiter) => _delimiter = delimiter;
  private string Header => string.Join(_delimiter, "UserId", "Email", "LastName", "FirstName", "BirthDate", "BirthPlace", "City");

  public IReadOnlyList<UserProfileRecord> Deserialize(string content)
  {
    var list = new List<UserProfileRecord>();
    if (string.IsNullOrWhiteSpace(content)) return list;

    foreach (var line in CsvRowFormat.Lines(content))
    {
      if (line.Equals(Header, StringComparison.OrdinalIgnoreCase))
        continue;

      var p = line.Split(_delimiter);
      if (p.Length != 7 || !Guid.TryParse(p[0], out var userId) ||
          !DateOnly.TryParse(p[4].Trim(), CsvRowFormat.Invariant, DateTimeStyles.None, out var birthDate))
        throw new FormatException("Invalid user profile row.");

      list.Add(new UserProfileRecord(
          userId,
          CsvRowFormat.NormalizeCell(p[1]),
          CsvRowFormat.NormalizeCell(p[2]),
          CsvRowFormat.NormalizeCell(p[3]),
          birthDate,
          CsvRowFormat.NormalizeCell(p[5]),
          CsvRowFormat.NormalizeCell(p[6])
      ));
    }
    return list;
  }

  public string Serialize(IEnumerable<UserProfileRecord> items)
  {
    var sb = new System.Text.StringBuilder();
    sb.AppendLine(Header);
    foreach (var x in items)
      sb.Append(SerializeLine(x));
    return sb.ToString();
  }

  public string SerializeHeaderOnly() => Header + "\n";

  public string SerializeLine(UserProfileRecord item)
      => CsvRowFormat.JoinRow(_delimiter, item.UserId.ToString(), item.Email, item.LastName, item.FirstName,
        item.BirthDate.ToString("yyyy-MM-dd", CsvRowFormat.Invariant), item.BirthPlace, item.City);
}
