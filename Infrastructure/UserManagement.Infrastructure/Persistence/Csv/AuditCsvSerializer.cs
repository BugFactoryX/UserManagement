namespace UserManagement.Infrastructure.Persistence.Csv;

internal class AuditCsvSerializer : ICsvSerializer<UserAuditRecord>
{
  private readonly string _delimiter;
  public AuditCsvSerializer(string delimiter) => _delimiter = delimiter;
  private string Header => string.Join(_delimiter, "AuditId", "UserId", "ChangedAtUtc", "ChangedByUserName",
    "ChangeType", "OldSnapshotJson", "NewSnapshotJson");

  public IReadOnlyList<UserAuditRecord> Deserialize(string content)
  {
    var list = new List<UserAuditRecord>();
    if (string.IsNullOrWhiteSpace(content)) return list;

    foreach (var line in CsvHelpers.Lines(content))
    {
      if (line.Equals(Header, StringComparison.OrdinalIgnoreCase))
        continue;

      var p = line.Split(_delimiter);
      if (p.Length != 7 ||
          !Guid.TryParse(p[0], out var auditId) ||
          !Guid.TryParse(p[1], out var userId) ||
          !DateTime.TryParse(p[2].Trim(), CsvHelpers.Invariant, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var changedAtUtc))
      {
        throw new FormatException("Invalid audit row.");
      }

      list.Add(new UserAuditRecord(
          auditId,
          userId,
          changedAtUtc,
          p[3].Trim(),
          ChangeTypeMapping.FromCode(p[4]),
          p[5].Trim(),
          p[6].Trim()
      ));
    }
    return list;
  }

  public string Serialize(IEnumerable<UserAuditRecord> items)
  {
    var sb = new StringBuilder();
    sb.AppendLine(Header);
    foreach (var x in items)
      sb.Append(SerializeLine(x));
    return sb.ToString();
  }

  public string SerializeHeaderOnly() => Header + "\n";

  public string SerializeLine(UserAuditRecord item)
  {
    var oldB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(item.OldSnapshotJson ?? ""));
    var newB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(item.NewSnapshotJson ?? ""));

    return CsvHelpers.JoinRow(_delimiter, item.AuditId.ToString(), item.UserId.ToString(),
      item.ChangedAtUtc.ToString("O", CsvHelpers.Invariant), item.ChangedByUserName, item.ChangeType.ToString(), oldB64, newB64);
  }
}
