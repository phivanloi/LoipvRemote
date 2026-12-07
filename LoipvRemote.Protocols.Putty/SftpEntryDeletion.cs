using Renci.SshNet;
using Renci.SshNet.Sftp;

namespace LoipvRemote.Protocols.Putty;

internal static class SftpEntryDeletion
{
    internal static async Task DeleteAsync(
        ISftpClient client, string path, bool isDirectory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parent = client.WorkingDirectory;
        var name = path[(path.LastIndexOf('/') + 1)..];
        if (!string.Equals(path, ChildPath(parent, name), StringComparison.Ordinal))
            throw new IOException("Select an entry in the current remote folder to delete.");

        await foreach (var entry in client.ListDirectoryAsync(parent, cancellationToken).ConfigureAwait(false))
        {
            if (!string.Equals(entry.Name, name, StringComparison.Ordinal))
                continue;

            if (entry.IsDirectory != isDirectory)
                throw new IOException("The selected remote entry changed. Refresh the list and try again.");

            await DeleteEntryAsync(parent, entry).ConfigureAwait(false);
            return;
        }

        throw new FileNotFoundException("The selected remote entry no longer exists.", path);

        async Task DeleteEntryAsync(string directory, ISftpFile entry)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entryPath = ChildPath(directory, entry.Name);
            if (!string.Equals(entry.FullName, entryPath, StringComparison.Ordinal))
                throw new IOException("The remote entry is outside the selected folder.");

            if (entry.IsDirectory && !entry.IsSymbolicLink)
            {
                var children = new List<ISftpFile>();
                await foreach (var child in client.ListDirectoryAsync(entryPath, cancellationToken).ConfigureAwait(false))
                {
                    if (child.Name is not "." and not "..")
                        children.Add(child);
                }

                foreach (var child in children)
                    await DeleteEntryAsync(entryPath, child).ConfigureAwait(false);
            }

            // Xóa mục lấy từ danh sách để SSH.NET không phân giải đường dẫn của liên kết.
            await entry.DeleteAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static string ChildPath(string directory, string name)
    {
        if (name.Length == 0 || name is "." or ".." || name.AsSpan().ContainsAny('/', '\\', '\0'))
            throw new IOException("The server supplied an invalid remote entry name.");

        return $"{directory.TrimEnd('/')}/{name}";
    }
}
