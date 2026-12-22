// Copyright (c) Alexandre Mutel. All rights reserved.
// This file is licensed under the BSD-Clause 2 license.
// See the license.txt file in the project root for more information.

using System.IO;
using System.Linq;
using System.Reflection;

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
        var fs = CreateFileSystem();

        Assert.IsTrue(fs.FileExists("/templates/index.html"));
        Assert.IsTrue(fs.DirectoryExists("/templates"));
        Assert.IsTrue(fs.DirectoryExists("/"));
        StringAssert.Contains(fs.ReadAllText("/templates/index.html"), "<h1>hello</h1>");
        Assert.IsTrue(fs.GetFileLength("/templates/index.html") > 0);
    }

    [TestMethod]
    public void TestDottedResourceNameMapping()
    {
        var fs = CreateFileSystem();

        // Embedded as Zio.Tests.TestData.Embedded.plain.txt (no LogicalName)
        Assert.IsTrue(fs.FileExists("/Zio/Tests/TestData/Embedded/plain.txt"));
        StringAssert.Contains(fs.ReadAllText("/Zio/Tests/TestData/Embedded/plain.txt"), "plain dotted resource");

        var stripped = new EmbeddedResourceFileSystem(
            typeof(TestEmbeddedResourceFileSystem).Assembly, rootNamespace: "Zio.Tests");
        Assert.IsTrue(stripped.FileExists("/TestData/Embedded/plain.txt"));
    }

    [TestMethod]
    public void TestEnumerate()
    {
        var fs = CreateFileSystem();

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
        var fs = CreateFileSystem();
        Assert.IsTrue(fs.FileExists("/TEMPLATES/INDEX.HTML"));

        var sensitive = new EmbeddedResourceFileSystem(
            typeof(TestEmbeddedResourceFileSystem).Assembly, isCaseSensitive: true);
        Assert.IsFalse(sensitive.FileExists("/TEMPLATES/INDEX.HTML"));
        Assert.IsTrue(sensitive.FileExists("/templates/index.html"));
    }

    [TestMethod]
    public void TestReadOnly()
    {
        var fs = CreateFileSystem();

        Assert.Throws<IOException>(() => fs.CreateDirectory("/new"));
        Assert.Throws<IOException>(() => fs.DeleteFile("/templates/index.html"));
        Assert.Throws<IOException>(() => fs.WriteAllText("/templates/index.html", "nope"));
        Assert.Throws<IOException>(() => fs.OpenFile("/templates/index.html", FileMode.Open, FileAccess.Write));
        Assert.IsTrue((fs.GetAttributes("/templates/index.html") & FileAttributes.ReadOnly) != 0);
        Assert.IsFalse(fs.CanWatch("/templates"));
    }

    [TestMethod]
    public void TestNotFound()
    {
        var fs = CreateFileSystem();

        Assert.IsFalse(fs.FileExists("/templates/missing.html"));
        Assert.Throws<FileNotFoundException>(() => fs.ReadAllText("/templates/missing.html"));
        Assert.Throws<DirectoryNotFoundException>(() => fs.ReadAllText("/missing/file.txt"));
        Assert.Throws<DirectoryNotFoundException>(() =>
            fs.EnumeratePaths("/missing", "*", SearchOption.TopDirectoryOnly, SearchTarget.Both).ToList());
    }

    [TestMethod]
    public void TestConvertPath()
    {
        var fs = CreateFileSystem();
        Assert.AreEqual("/templates/index.html",
            fs.ConvertPathFromInternal("/templates/index.html").FullName);
        Assert.AreEqual("/templates/index.html", fs.ConvertPathToInternal("/templates/index.html"));
    }
}
