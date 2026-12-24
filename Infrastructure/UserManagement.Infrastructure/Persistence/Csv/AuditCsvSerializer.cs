namespace UserManagement.Infrastructure.Persistence.Csv;

internal sealed class AuditCsvSerializer(string delimiter) : ICsvSerializer<UserAuditRecord>
{
  private static readonly Encoding SnapshotEncoding = new UTF8Encoding(false, true);
  private string Header => string.Join(delimiter, "AuditId", "UserId", "ChangedAtUtc", "ChangedByUserName",
    "ChangeType", "OldSnapshotJson", "NewSnapshotJson");

  public IReadOnlyList<UserAuditRecord> Deserialize(string content)
  {
    var records = new List<UserAuditRecord>();
    if (string.IsNullOrWhiteSpace(content))
    {
      return records;
    }

    foreach (var line in CsvRowFormat.Lines(content))
    {
      if (line.Equals(Header, StringComparison.OrdinalIgnoreCase))
      {
        continue;
      }

      var fields = line.Split(delimiter);
      if (fields.Length != 7 ||
          !Guid.TryParse(fields[0], out var auditId) ||
          !Guid.TryParse(fields[1], out var userId) ||
          !DateTime.TryParse(fields[2].Trim(), CsvRowFormat.Invariant,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var changedAtUtc))
      {
        throw new FormatException("Invalid audit row.");
      }

      records.Add(new UserAuditRecord(auditId, userId, changedAtUtc, fields[3].Trim(),
        ChangeTypeMapping.FromCode(fields[4]), DecodeSnapshot(fields[5]), DecodeSnapshot(fields[6])));
    }

    return records;
  }

  public string Serialize(IEnumerable<UserAuditRecord> items)
  {
    var content = new StringBuilder();
    content.AppendLine(Header);
    foreach (var item in items)
    {
      content.Append(SerializeLine(item));
    }

    return content.ToString();
  }

  public string SerializeHeaderOnly() => Header + "\n";

  public string SerializeLine(UserAuditRecord item)
  {
    var oldSnapshot = EncodeSnapshot(item.OldSnapshotJson);
    var newSnapshot = EncodeSnapshot(item.NewSnapshotJson);

    return CsvRowFormat.JoinRow(delimiter, item.AuditId.ToString(), item.UserId.ToString(),
      item.ChangedAtUtc.ToString("O", CsvRowFormat.Invariant), item.ChangedByUserName, item.ChangeType.ToCode(),
      oldSnapshot, newSnapshot);
  }

  private static string EncodeSnapshot(string? snapshot)
  {
    try
    {
      return Convert.ToBase64String(SnapshotEncoding.GetBytes(snapshot ?? string.Empty));
    }
    catch (EncoderFallbackException)
    {
      throw new FormatException("Invalid audit snapshot encoding.");
    }
  }

  private static string DecodeSnapshot(string encoded)
  {
    try
    {
      return SnapshotEncoding.GetString(Convert.FromBase64String(encoded));
    }
    catch (Exception ex) when (ex is FormatException or DecoderFallbackException)
    {
      throw new FormatException("Invalid audit snapshot.");
    }
  }
}
