namespace UserManagement.Infrastructure.Persistence.Context;

// Called only under the FileDbContext gate. Deleting the marker commits the pair.
internal sealed class FileDbPairWrite(FileDbOptions options)
{
  private static StringComparer PathComparer => OperatingSystem.IsWindows()
    ? StringComparer.OrdinalIgnoreCase
    : StringComparer.Ordinal;

  private readonly string _credentials = Path.GetFullPath(options.CredentialsPath);
  private readonly string _users = Path.GetFullPath(options.UsersPath);
  private readonly string _marker = Path.GetFullPath(options.CredentialsPath) + ".pair.pending";

  internal static bool HasDistinctPaths(FileDbOptions options)
  {
    if (string.IsNullOrWhiteSpace(options.CredentialsPath) ||
        string.IsNullOrWhiteSpace(options.UsersPath) ||
        string.IsNullOrWhiteSpace(options.UserAuditPath))
      return false;

    var credentials = Path.GetFullPath(options.CredentialsPath);
    var users = Path.GetFullPath(options.UsersPath);
    var audit = Path.GetFullPath(options.UserAuditPath);
    var marker = credentials + ".pair.pending";
    string[] paths = [credentials, users, audit, marker, marker + ".tmp",
      credentials + ".tmp", users + ".tmp", credentials + ".bak", users + ".bak",
      credentials + ".bak.tmp", users + ".bak.tmp"];
    return paths.Distinct(PathComparer).Count() == paths.Length;
  }

  internal static void RequireDirectPath(string path)
  {
    for (string? item = Path.GetFullPath(path); item is not null; item = Path.GetDirectoryName(item))
    {
      try
      {
        if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0)
          throw new IOException("FileDb requires data and recovery paths without filesystem links.");
      }
      catch (FileNotFoundException)
      {
      }
      catch (DirectoryNotFoundException)
      {
      }
    }
  }

  internal async Task SaveAsync(byte[] credentials, byte[] users, CancellationToken ct)
  {
    var originals = new PendingWrite
    {
      CredentialsPath = _credentials,
      UsersPath = _users,
      Credentials = await ReadIfPresentAsync(_credentials, ct),
      Users = await ReadIfPresentAsync(_users, ct)
    };

    try
    {
      await StageAsync(_credentials, credentials, ct);
      await StageAsync(_users, users, ct);
      await StageAsync(_marker, JsonSerializer.SerializeToUtf8Bytes(originals), ct);
      await SaveBackupAsync(_credentials, originals.Credentials, ct);
      await SaveBackupAsync(_users, originals.Users, ct);

      // Cancellation is safe until publication. Completion or rollback must finish under the gate.
      ct.ThrowIfCancellationRequested();
      File.Move(_marker + ".tmp", _marker);

      var step = "credentials file";
      try
      {
        File.Move(_credentials + ".tmp", _credentials, overwrite: true);
        step = "profile file";
        File.Move(_users + ".tmp", _users, overwrite: true);
        step = "commit marker";
        File.Delete(_marker);
      }
      catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
      {
        await RestoreAsync(originals);
        throw new IOException($"FileDb failed to publish the {step}. The previous user data was restored.", ex);
      }
    }
    finally
    {
      DeleteTemporary(_credentials);
      DeleteTemporary(_users);
      DeleteTemporary(_marker);
      DeleteTemporary(_credentials + ".bak");
      DeleteTemporary(_users + ".bak");
    }
  }

  internal async Task RecoverAsync()
  {
    RequireDirectPath(_credentials);
    RequireDirectPath(_users);
    RequireDirectPath(_marker);
    var content = await ReadIfPresentAsync(_marker, CancellationToken.None);
    if (content is null)
      return;

    PendingWrite? pending;
    try
    {
      pending = JsonSerializer.Deserialize<PendingWrite>(content);
    }
    catch (JsonException)
    {
      throw new IOException("FileDb recovery marker is invalid.");
    }

    if (pending is null || !PathComparer.Equals(pending.CredentialsPath, _credentials) ||
        !PathComparer.Equals(pending.UsersPath, _users))
      throw new IOException("FileDb recovery marker does not match the configured files.");

    await RestoreAsync(pending);
    DeleteTemporary(_credentials);
    DeleteTemporary(_users);
    DeleteTemporary(_marker);
  }

  private async Task RestoreAsync(PendingWrite pending)
  {
    try
    {
      await RestoreFileAsync(_credentials, pending.Credentials);
      await RestoreFileAsync(_users, pending.Users);
      File.Delete(_marker);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
      throw new IOException("FileDb recovery is pending. User data is unavailable until both files can be restored.", ex);
    }
  }

  private static async Task RestoreFileAsync(string path, byte[]? original)
  {
    var current = await ReadIfPresentAsync(path, CancellationToken.None);
    if (original is null)
    {
      if (current is not null)
        File.Delete(path);
    }
    else if (current is null || !current.AsSpan().SequenceEqual(original))
    {
      await StageAsync(path, original, CancellationToken.None);
      File.Move(path + ".tmp", path, overwrite: true);
    }
  }

  private static async Task<byte[]?> ReadIfPresentAsync(string path, CancellationToken ct)
  {
    try
    {
      return await File.ReadAllBytesAsync(path, ct);
    }
    catch (FileNotFoundException)
    {
      return null;
    }
    catch (DirectoryNotFoundException)
    {
      return null;
    }
  }

  private static async Task StageAsync(string path, byte[] content, CancellationToken ct)
  {
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    var temporary = path + ".tmp";
    // The sibling path is reserved for staging, including leftovers from an interrupted restore.
    RequireDirectPath(temporary);
    File.Delete(temporary);
    await using var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write,
      FileShare.None, bufferSize: 4096, FileOptions.Asynchronous);
    await target.WriteAsync(content, ct);
    target.Flush(flushToDisk: true);
  }

  private static async Task SaveBackupAsync(string path, byte[]? content, CancellationToken ct)
  {
    if (content is null) return;

    var backup = path + ".bak";
    RequireDirectPath(backup);
    await StageAsync(backup, content, ct);
    File.Move(backup + ".tmp", backup, overwrite: true);
  }

  private static void DeleteTemporary(string path)
  {
    try
    {
      var temporary = path + ".tmp";
      RequireDirectPath(temporary);
      File.Delete(temporary);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
      // Leftovers can be overwritten by the next stage. Recovery relies on the marker.
    }
  }

  private sealed class PendingWrite
  {
    public required string CredentialsPath { get; init; }
    public required string UsersPath { get; init; }
    public required byte[]? Credentials { get; init; }
    public required byte[]? Users { get; init; }
  }
}
