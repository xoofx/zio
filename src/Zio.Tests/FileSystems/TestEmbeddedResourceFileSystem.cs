// Copyright (c) Alexandre Mutel. All rights reserved.
// This file is licensed under the BSD-Clause 2 license.
// See the license.txt file in the project root for more information.

using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using Zio.FileSystems;

namespace Zio.Tests.FileSystems;

[TestClass]
public class TestEmbeddedResourceFileSystem
{
    private static EmbeddedResourceFileSystem CreateFileSystem()
    {
        return new EmbeddedResourceFileSystem(typeof(TestEmbeddedResourceFileSystem).Assembly);
    }

    [TestMethod]
    public void TestLogicalNamePaths()
    {
        using var fs = CreateFileSystem();

        Assert.IsTrue(fs.FileExists("/templates/index.html"));
        Assert.IsTrue(fs.DirectoryExists("/templates"));
        Assert.IsTrue(fs.DirectoryExists("/"));
        StringAssert.Contains(fs.ReadAllText("/templates/index.html"), "<h1>hello</h1>");
        Assert.IsTrue(fs.GetFileLength("/templates/index.html") > 0);
    }

    [TestMethod]
    public void TestDottedResourceNameMapping()
    {
        using var fs = CreateFileSystem();

        // Embedded as Zio.Tests.TestData.Embedded.plain.txt (no LogicalName)
        Assert.IsTrue(fs.FileExists("/Zio/Tests/TestData/Embedded/plain.txt"));
        StringAssert.Contains(fs.ReadAllText("/Zio/Tests/TestData/Embedded/plain.txt"), "plain dotted resource");

        using var stripped = new EmbeddedResourceFileSystem(
            typeof(TestEmbeddedResourceFileSystem).Assembly, rootNamespace: "Zio.Tests");
        UPath path = "/TestData/Embedded/plain.txt";
        Assert.IsTrue(stripped.FileExists(path));
        Assert.AreEqual(path, stripped.ConvertPathFromInternal(stripped.ConvertPathToInternal(path)));
        Assert.AreEqual((UPath)"/templates/index.html", stripped.ConvertPathFromInternal("/templates/index.html"));
    }

    [TestMethod]
    public void TestEnumerate()
    {
        using var fs = CreateFileSystem();

        var templates = fs.EnumerateFiles("/templates").Select(p => p.FullName).ToList();
        CollectionAssert.Contains(templates, "/templates/index.html");

        var all = fs.EnumeratePaths("/", "*", SearchOption.AllDirectories, SearchTarget.File)
            .Select(p => p.FullName).ToList();
        CollectionAssert.Contains(all, "/templates/index.html");
        CollectionAssert.Contains(all, "/config/default.json");

        var items = fs.EnumerateItems("/", SearchOption.TopDirectoryOnly).ToList();
        Assert.IsTrue(items.Any(i => i.Path.FullName == "/templates" && i.IsDirectory));
    }

    [TestMethod]
    public void TestCaseInsensitiveByDefault()
    {
        using var fs = CreateFileSystem();
        Assert.IsTrue(fs.FileExists("/TEMPLATES/INDEX.HTML"));

        using var sensitive = new EmbeddedResourceFileSystem(
            typeof(TestEmbeddedResourceFileSystem).Assembly, isCaseSensitive: true);
        Assert.IsFalse(sensitive.FileExists("/TEMPLATES/INDEX.HTML"));
        Assert.IsTrue(sensitive.FileExists("/templates/index.html"));
    }

    [TestMethod]
    public void TestEnumerationUsesConfiguredCase()
    {
        using var fs = CreateFileSystem();
        UPath file = "/templates/index.html";
        Assert.AreEqual(file, fs.EnumerateFiles("/TEMPLATES").Single());
        Assert.AreEqual(file, fs.EnumerateFiles("/", "TEMPLATES/INDEX.HTML").Single());
        Assert.AreEqual(file, fs.EnumerateFiles("/TEMPLATES", "*.HTML", SearchOption.AllDirectories).Single());
        Assert.AreEqual(file, fs.EnumerateItems("/TEMPLATES", SearchOption.AllDirectories).Single().Path);

        using var sensitive = new EmbeddedResourceFileSystem(GetType().Assembly, isCaseSensitive: true);
        Assert.Throws<DirectoryNotFoundException>(() => sensitive.EnumerateFiles("/TEMPLATES").ToList());
        Assert.IsFalse(sensitive.EnumerateFiles("/templates", "*.HTML").Any());
    }

    [TestMethod]
    public void TestItemMetadata()
    {
        using var fs = CreateFileSystem();
        foreach (var item in fs.EnumerateItems("/", SearchOption.AllDirectories))
        {
            Assert.AreEqual(fs.GetAttributes(item.Path), item.Attributes);
            Assert.AreEqual(fs.GetCreationTime(item.Path), item.CreationTime.LocalDateTime);
            Assert.AreEqual(fs.GetLastWriteTime(item.Path), item.LastWriteTime.LocalDateTime);
            Assert.AreEqual(fs.GetLastAccessTime(item.Path), item.LastAccessTime.LocalDateTime);
            Assert.AreEqual(item.IsDirectory ? 0 : fs.GetFileLength(item.Path), item.Length);
        }
    }

    [TestMethod]
    public void TestResourceCollisionsAreIndependentOfManifestOrder()
    {
        var names = new[] { "/templates", "/templates/index.html", "templates.index.html", "/templates/INDEX.html" };
        foreach (var order in new[] { names, names.Reverse().ToArray() })
        {
            using var fs = new EmbeddedResourceFileSystem(new ResourceAssembly(order));
            Assert.IsFalse(fs.FileExists("/templates"));
            Assert.IsTrue(fs.EnumerateItems("/", SearchOption.TopDirectoryOnly).Single().IsDirectory);
            Assert.AreEqual("/templates/INDEX.html", fs.ConvertPathToInternal("/templates/index.html"));
            Assert.AreEqual(1, fs.EnumerateFiles("/templates").Count());
        }

        using var sensitive = new EmbeddedResourceFileSystem(new ResourceAssembly(names), isCaseSensitive: true);
        Assert.AreEqual(2, sensitive.EnumerateFiles("/templates").Count());
    }

    [TestMethod]
    public void TestResourceStreamOwnership()
    {
        var assembly = new ResourceAssembly(new[] { "/file" });
        using var fs = new EmbeddedResourceFileSystem(assembly);
        using (var stream = fs.OpenFile("/file", FileMode.Open, FileAccess.Read))
        {
            Assert.AreSame(assembly.LastStream, stream);
            Assert.AreEqual(1, stream.ReadByte());
        }
        Assert.IsFalse(assembly.LastStream.CanRead);
        Assert.AreEqual(3L, fs.GetFileLength("/file"));
        Assert.IsFalse(assembly.LastStream.CanRead);

        assembly.Writable = true;
        using var copy = fs.OpenFile("/file", FileMode.Open, FileAccess.Read);
        Assert.IsFalse(assembly.LastStream.CanRead);
        Assert.IsFalse(copy.CanWrite);
        Assert.AreEqual(1, copy.ReadByte());
    }

    private sealed class ResourceAssembly : Assembly
    {
        private readonly string[] _names;

        public ResourceAssembly(string[] names) => _names = names;
        public bool Writable { get; set; }
        public Stream LastStream { get; private set; }
        public override string[] GetManifestResourceNames() => _names.ToArray();
        public override Stream GetManifestResourceStream(string name) =>
            LastStream = new MemoryStream(new byte[] { 1, 2, 3 }, Writable);
    }

#if NET10_0_OR_GREATER && !ZIO_NO_ASYNC
    [TestMethod]
    public async Task TestAsyncResourcePathsAndMetadata()
    {
        await using var fs = new EmbeddedResourceFileSystemAsync(GetType().Assembly, "Zio.Tests");
        UPath path = "/TestData/Embedded/plain.txt";
        Assert.AreEqual(path, await fs.ConvertPathFromInternalAsync(await fs.ConvertPathToInternalAsync(path)));
        using var stream = await fs.OpenFileAsync(path, FileMode.Open, FileAccess.Read);
        Assert.IsFalse(stream.CanWrite);
        var count = 0;
        await foreach (var item in fs.EnumerateItemsAsync("/TESTDATA", SearchOption.AllDirectories))
        {
            if (item.Path == path)
            {
                Assert.AreEqual(stream.Length, item.Length);
                Assert.AreEqual(FileAttributes.ReadOnly, item.Attributes);
                count++;
            }
        }
        Assert.AreEqual(1, count);
    }
#endif

    [TestMethod]
    public void TestReadOnly()
    {
        using var fs = CreateFileSystem();

        Assert.Throws<IOException>(() => fs.CreateDirectory("/new"));
        Assert.Throws<IOException>(() => fs.DeleteFile("/templates/index.html"));
        Assert.Throws<IOException>(() => fs.WriteAllText("/templates/index.html", "nope"));
        Assert.Throws<IOException>(() => fs.OpenFile("/templates/index.html", FileMode.Open, FileAccess.Write));
        Assert.IsTrue((fs.GetAttributes("/templates/index.html") & FileAttributes.ReadOnly) != 0);
        Assert.IsFalse(fs.CanWatch("/templates"));
        using var stream = fs.OpenFile("/templates/index.html", FileMode.Open, FileAccess.Read);
        Assert.IsFalse(stream.CanWrite);
        Assert.Throws<NotSupportedException>(() => stream.WriteByte(1));
    }

    [TestMethod]
    public void TestNotFound()
    {
        using var fs = CreateFileSystem();

        Assert.IsFalse(fs.FileExists("/templates/missing.html"));
        Assert.Throws<FileNotFoundException>(() => fs.ReadAllText("/templates/missing.html"));
        Assert.Throws<DirectoryNotFoundException>(() => fs.ReadAllText("/missing/file.txt"));
        Assert.Throws<DirectoryNotFoundException>(() =>
            fs.EnumeratePaths("/missing", "*", SearchOption.TopDirectoryOnly, SearchTarget.Both).ToList());
    }

    [TestMethod]
    public void TestConvertPath()
    {
        using var fs = CreateFileSystem();
        Assert.AreEqual("/templates/index.html",
            fs.ConvertPathFromInternal("/templates/index.html").FullName);
        Assert.AreEqual("/templates/index.html", fs.ConvertPathToInternal("/templates/index.html"));
    }
}
