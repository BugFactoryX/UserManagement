namespace UserManagement.Infrastructure.Persistence.Context;

internal class FileDbContext(
  IOptions<FileDbOptions> _options,
  CredentialsCsvSerializer _credentialsSerializer,
  UsersCsvSerializer _userSerializer,
  AuditCsvSerializer _auditSerializer) : IFileDbContext
{
  // The singleton gate covers recovery, reads and writes in this process.
  private readonly SemaphoreSlim _lock = new(1, 1);
  private readonly FileDbPairWrite _pairWrite = new(_options.Value);

  public async Task AppendAuditAsync(UserAuditRecord entry, CancellationToken ct)
  {
    await _lock.WaitAsync(ct);
    try
    {
      var path = _options.Value.UserAuditPath;
      var line = _auditSerializer.SerializeLine(entry);
      FileDbPairWrite.RequireDirectPath(path);
      Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);

      var exists = File.Exists(path);
      var mode = exists ? FileMode.Open : FileMode.CreateNew;
      var header = _auditSerializer.SerializeHeaderOnly();
      var encoding = _options.Value.Encoding;
      await using var file = new FileStream(path, mode, FileAccess.ReadWrite, FileShare.Read,
        bufferSize: 4096, FileOptions.Asynchronous);
      if (exists)
      {
        using var reader = new StreamReader(file, encoding, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var storedHeader = await reader.ReadLineAsync(ct);
        if (!header.TrimEnd('\n').Equals(storedHeader, StringComparison.OrdinalIgnoreCase))
          throw new FormatException("Invalid audit file header.");

        encoding = reader.CurrentEncoding;
        var newline = encoding.GetBytes("\n");
        var tail = new byte[newline.Length];
        file.Seek(-newline.Length, SeekOrigin.End);
        await file.ReadExactlyAsync(tail, ct);
        if (!tail.AsSpan().SequenceEqual(newline))
          throw new FormatException("The audit file ends with an incomplete row.");
      }
      else
      {
        line = header + line;
      }

      file.Seek(0, SeekOrigin.End);
      await using var writer = new StreamWriter(file, encoding, leaveOpen: true);
      await writer.WriteAsync(line.AsMemory(), ct);
    }
    finally
    {
      _lock.Release();
    }
  }

  public Task<IReadOnlyList<CredentialRecord>> ReadCredentialsAsync(CancellationToken ct)
    => WithLockAsync(() => ReadAsync(_options.Value.CredentialsPath, _credentialsSerializer, ct), ct);

  public Task<IReadOnlyList<UserProfileRecord>> ReadUsersAsync(CancellationToken ct)
    => WithLockAsync(() => ReadAsync(_options.Value.UsersPath, _userSerializer, ct), ct);

  public Task<FileDbState> ReadStateAsync(CancellationToken ct)
    => WithLockAsync(() => ReadStateUnlockedAsync(ct), ct);

  public Task<TResult> WithWriteLockAsync<TResult>(Func<FileDbState, Task<TResult>> action, CancellationToken ct)
    => WithLockAsync(async () =>
    {
      var original = await ReadStateUnlockedAsync(ct);
      var state = new FileDbState(original.Credentials.ToList(), original.Users.ToList());
      var result = await action(state);
      if (!original.Credentials.SequenceEqual(state.Credentials) || !original.Users.SequenceEqual(state.Users))
      {
        var credentials = Encode(_credentialsSerializer.Serialize(state.Credentials));
        var users = Encode(_userSerializer.Serialize(state.Users));
        await _pairWrite.SaveAsync(credentials, users, ct);
      }

      return result;
    }, ct);

  private async Task<TResult> WithLockAsync<TResult>(Func<Task<TResult>> action, CancellationToken ct)
  {
    await _lock.WaitAsync(ct);
    try
    {
      // A published marker must be resolved even if the request is cancelled during recovery.
      await _pairWrite.RecoverAsync();
      ct.ThrowIfCancellationRequested();
      return await action();
    }
    finally
    {
      _lock.Release();
    }
  }

  private async Task<FileDbState> ReadStateUnlockedAsync(CancellationToken ct)
    => new(
      (await ReadAsync(_options.Value.CredentialsPath, _credentialsSerializer, ct)).ToList(),
      (await ReadAsync(_options.Value.UsersPath, _userSerializer, ct)).ToList());

  private async Task<IReadOnlyList<T>> ReadAsync<T>(string path, ICsvSerializer<T> serializer, CancellationToken ct)
  {
    string content;
    try
    {
      content = await File.ReadAllTextAsync(path, _options.Value.Encoding, ct);
    }
    catch (FileNotFoundException)
    {
      return Array.Empty<T>();
    }
    catch (DirectoryNotFoundException)
    {
      return Array.Empty<T>();
    }

    return serializer.Deserialize(content);
  }

  private byte[] Encode(string content)
  {
    var encoding = _options.Value.Encoding;
    var bytes = encoding.GetBytes(content);
    var preamble = encoding.GetPreamble();
    return preamble.Length == 0 ? bytes : [.. preamble, .. bytes];
  }
}
