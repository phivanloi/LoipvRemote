using LoipvRemote.Protocols.Putty;
using NSubstitute;
using NUnit.Framework;
using Renci.SshNet;
using Renci.SshNet.Sftp;

namespace LoipvRemote.WinUI.Tests.Protocols;

public sealed class SftpEntryDeletionTests
{
    [Test]
    public async Task DeletesContentsBeforeTheirFoldersAndDoesNotFollowLinks()
    {
        var client = Substitute.For<ISftpClient>();
        client.WorkingDirectory.Returns("/parent");
        var root = Entry("/parent/tree", isDirectory: true);
        var nested = Entry("/parent/tree/nested", isDirectory: true);
        var file = Entry("/parent/tree/nested/.env");
        var link = Entry("/parent/tree/link");
        link.IsSymbolicLink.Returns(true);
        var sibling = Entry("/parent/keep", isDirectory: true);
        var self = Entry("/parent/tree/.", isDirectory: true);
        var parent = Entry("/parent/tree/..", isDirectory: true);
        client.ListDirectoryAsync("/parent", default).Returns(List(root, sibling));
        client.ListDirectoryAsync("/parent/tree", default).Returns(List(self, parent, nested, link));
        client.ListDirectoryAsync("/parent/tree/nested", default).Returns(List(file));

        await SftpEntryDeletion.DeleteAsync(client, root.FullName, isDirectory: true, CancellationToken.None);

        Received.InOrder(() =>
        {
            _ = file.DeleteAsync();
            _ = nested.DeleteAsync();
            _ = link.DeleteAsync();
            _ = root.DeleteAsync();
        });
        _ = client.DidNotReceive().ListDirectoryAsync(link.FullName, default);
        _ = sibling.DidNotReceive().DeleteAsync();
        _ = self.DidNotReceive().DeleteAsync();
        _ = parent.DidNotReceive().DeleteAsync();
    }

    [TestCase("/")]
    [TestCase("/parent")]
    [TestCase("/parent/..")]
    [TestCase("/elsewhere/folder")]
    public async Task RejectsPathsOutsideTheCurrentListing(string path)
    {
        var client = Substitute.For<ISftpClient>();
        client.WorkingDirectory.Returns("/parent");

        await Assert.ThrowsAsync<IOException>(() =>
            SftpEntryDeletion.DeleteAsync(client, path, isDirectory: true, CancellationToken.None));

        _ = client.DidNotReceiveWithAnyArgs().ListDirectoryAsync(default!, default);
    }

    [Test]
    public async Task RejectsChildrenReturnedFromOutsideTheSelectedTree()
    {
        var client = Substitute.For<ISftpClient>();
        client.WorkingDirectory.Returns("/parent");
        var root = Entry("/parent/tree", isDirectory: true);
        var outside = Entry("/elsewhere/file");
        client.ListDirectoryAsync("/parent", default).Returns(List(root));
        client.ListDirectoryAsync("/parent/tree", default).Returns(List(outside));

        await Assert.ThrowsAsync<IOException>(() =>
            SftpEntryDeletion.DeleteAsync(client, root.FullName, isDirectory: true, CancellationToken.None));

        _ = outside.DidNotReceive().DeleteAsync();
        _ = root.DidNotReceive().DeleteAsync();
    }

    private static ISftpFile Entry(string path, bool isDirectory = false)
    {
        var entry = Substitute.For<ISftpFile>();
        entry.FullName.Returns(path);
        entry.Name.Returns(path[(path.LastIndexOf('/') + 1)..]);
        entry.IsDirectory.Returns(isDirectory);
        return entry;
    }

    private static async IAsyncEnumerable<ISftpFile> List(params ISftpFile[] entries)
    {
        await Task.Yield();
        foreach (var entry in entries)
            yield return entry;
    }
}
