namespace UserManagement.Infrastructure.Persistence.Csv;

internal class CredentialsCsvSerializer : ICsvSerializer<CredentialRecord>
{
  private readonly string _delimiter;
  public CredentialsCsvSerializer(string delimiter) => _delimiter = delimiter;
  private string Header => string.Join(_delimiter, "UserId", "UserName", "PasswordHash");

  public IReadOnlyList<CredentialRecord> Deserialize(string content)
  {
    var list = new List<CredentialRecord>();
    if (string.IsNullOrWhiteSpace(content)) return list;

    foreach (var line in CsvRowFormat.Lines(content))
    {
      if (line.Equals(Header, StringComparison.OrdinalIgnoreCase))
        continue;

      var p = line.Split(_delimiter);
      if (p.Length != 3 || !Guid.TryParse(p[0], out var userId))
      {
        throw new FormatException("Invalid credentials row.");
      }

      list.Add(new CredentialRecord(
          userId,
          CsvRowFormat.NormalizeCell(p[1]),
          CsvRowFormat.NormalizeCell(p[2])
      ));
    }
    return list;
  }

  public string Serialize(IEnumerable<CredentialRecord> items)
  {
    var sb = new System.Text.StringBuilder();
    sb.AppendLine(Header);
    foreach (var x in items)
      sb.Append(SerializeLine(x));
    return sb.ToString();
  }

  public string SerializeHeaderOnly() => Header + "\n";

  public string SerializeLine(CredentialRecord item)
      => CsvRowFormat.JoinRow(_delimiter, item.UserId.ToString(), item.UserName, item.PasswordHash);
}
