namespace UserManagement.Infrastructure.Persistence.Context;

internal sealed class FileDbContext(
  IOptions<FileDbOptions> options,
  ICsvSerializer<CredentialRecord> credentialsSerializer,
  ICsvSerializer<UserProfileRecord> userSerializer,
  ICsvSerializer<UserAuditRecord> auditSerializer) : IFileDbContext, IDisposable
{
  // The singleton gate covers recovery, reads and writes in this process.
  private readonly SemaphoreSlim gate = new(1, 1);
  private readonly FileDbPairWrite pairWrite = new(options.Value);
  private static readonly Encoding[] ByteOrderMarkEncodings =
  [
    new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
    new UTF8Encoding(true, true), new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true)
  ];

  public async Task AppendAuditAsync(IReadOnlyList<UserAuditRecord> entries, CancellationToken ct)
  {
    if (entries.Count == 0)
    {
      return;
    }

    await gate.WaitAsync(ct);
    try
    {
      var path = options.Value.UserAuditPath;
      var content = string.Concat(entries.Select(auditSerializer.SerializeLine));
      FileDbPairWrite.RequireDirectPath(path);
      Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
      var header = auditSerializer.SerializeHeaderOnly();
      var encoding = options.Value.Encoding;
      await using var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read,
        bufferSize: 4096, FileOptions.Asynchronous);
      var originalLength = file.Length;

      if (originalLength > 0)
      {
        using (var reader = new StreamReader(file, encoding, detectEncodingFromByteOrderMarks: true, leaveOpen: true))
        {
          var storedHeader = await reader.ReadLineAsync(ct);
          if (!header.TrimEnd('\n').Equals(storedHeader, StringComparison.OrdinalIgnoreCase))
          {
            throw new FormatException("Invalid audit file header.");
          }

          encoding = reader.CurrentEncoding;
        }

        var newline = encoding.GetBytes("\n");
        var tail = new byte[newline.Length];
        file.Seek(-newline.Length, SeekOrigin.End);
        await file.ReadExactlyAsync(tail, ct);
        if (!tail.AsSpan().SequenceEqual(newline))
        {
          throw new FormatException("The audit file ends with an incomplete row.");
        }
      }
      else
      {
        content = header + content;
      }

      byte[] bytes;
      try
      {
        bytes = StrictEncoding(encoding).GetBytes(content);
      }
      catch (EncoderFallbackException)
      {
        throw new FormatException("Audit data cannot be encoded with the configured encoding.");
      }

      if (originalLength == 0 && encoding.GetPreamble() is { Length: > 0 } preamble)
      {
        bytes = [.. preamble, .. bytes];
      }

      file.Seek(0, SeekOrigin.End);
      try
      {
        await file.WriteAsync(bytes, ct);
        file.Flush(flushToDisk: true);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
      {
        try
        {
          file.SetLength(originalLength);
          file.Flush(flushToDisk: true);
        }
        catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException)
        {
          throw new IOException("The audit append could not be rolled back. Audit storage requires recovery.", rollback);
        }

        throw;
      }
    }
    finally
    {
      gate.Release();
    }
  }

  public Task<IReadOnlyList<CredentialRecord>> ReadCredentialsAsync(CancellationToken ct)
    => WithLockAsync(() => ReadAsync(options.Value.CredentialsPath, credentialsSerializer, ct), ct);

  public Task<IReadOnlyList<UserProfileRecord>> ReadUsersAsync(CancellationToken ct)
    => WithLockAsync(() => ReadAsync(options.Value.UsersPath, userSerializer, ct), ct);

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
        var credentials = Encode(credentialsSerializer.Serialize(state.Credentials));
        var users = Encode(userSerializer.Serialize(state.Users));
        await pairWrite.SaveAsync(credentials, users, ct);
      }

      return result;
    }, ct);

  private async Task<TResult> WithLockAsync<TResult>(Func<Task<TResult>> action, CancellationToken ct)
  {
    await gate.WaitAsync(ct);
    try
    {
      // A published marker must be resolved even if the request is cancelled during recovery.
      await pairWrite.RecoverAsync();
      ct.ThrowIfCancellationRequested();
      return await action();
    }
    finally
    {
      gate.Release();
    }
  }

  private async Task<FileDbState> ReadStateUnlockedAsync(CancellationToken ct) => new(
    (await ReadAsync(options.Value.CredentialsPath, credentialsSerializer, ct)).ToList(),
    (await ReadAsync(options.Value.UsersPath, userSerializer, ct)).ToList());

  private async Task<IReadOnlyList<T>> ReadAsync<T>(string path, ICsvSerializer<T> serializer, CancellationToken ct)
  {
    byte[] content;
    try
    {
      content = await File.ReadAllBytesAsync(path, ct);
    }
    catch (FileNotFoundException)
    {
      return Array.Empty<T>();
    }
    catch (DirectoryNotFoundException)
    {
      return Array.Empty<T>();
    }

    return serializer.Deserialize(Decode(content, options.Value.Encoding));
  }

  private byte[] Encode(string content)
  {
    var encoding = options.Value.Encoding;
    try
    {
      var bytes = StrictEncoding(encoding).GetBytes(content);
      var preamble = encoding.GetPreamble();
      return preamble.Length == 0 ? bytes : [.. preamble, .. bytes];
    }
    catch (EncoderFallbackException)
    {
      throw new FormatException("FileDb data cannot be encoded with the configured encoding.");
    }
  }

  private static string Decode(byte[] content, Encoding fallbackEncoding)
  {
    // Recognize the same Unicode BOMs accepted by the former StreamReader path.
    var encoding = ByteOrderMarkEncodings.FirstOrDefault(candidate =>
      content.AsSpan().StartsWith(candidate.GetPreamble())) ?? fallbackEncoding;
    var preamble = encoding.GetPreamble();
    var offset = content.AsSpan().StartsWith(preamble) ? preamble.Length : 0;
    try
    {
      return StrictEncoding(encoding).GetString(content, offset, content.Length - offset);
    }
    catch (DecoderFallbackException)
    {
      throw new FormatException("Invalid FileDb text encoding.");
    }
  }

  private static Encoding StrictEncoding(Encoding encoding) =>
    Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);

  public void Dispose() => gate.Dispose();
}
