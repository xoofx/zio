// Copyright (c) Alexandre Mutel. All rights reserved.
// This file is licensed under the BSD-Clause 2 license. 
// See the license.txt file in the project root for more information.

using System.IO;
using System.Text;

using Zio.FileSystems;

namespace Zio.Tests.FileSystems;

public abstract class TestFileSystemCompactBase : TestFileSystemBase
{
    protected IFileSystem fs;

    protected TestFileSystemCompactBase()
    {
    }

    [TestMethod]
    public void TestDirectory()
    {
        Assert.IsTrue(fs.DirectoryExists("/"));
        Assert.IsFalse(fs.DirectoryExists(null));

        // Test CreateDirectory
        fs.CreateDirectory("/test");
        Assert.IsTrue(fs.DirectoryExists("/test"));
        Assert.IsFalse(fs.DirectoryExists("/test2"));

        // Test CreateDirectory (sub folders)
        fs.CreateDirectory("/test/test1/test2/test3");
        Assert.IsTrue(fs.DirectoryExists("/test/test1/test2/test3"));
        Assert.IsTrue(fs.DirectoryExists("/test/test1/test2"));
        Assert.IsTrue(fs.DirectoryExists("/test/test1"));
        Assert.IsTrue(fs.DirectoryExists("/test"));

        // Test DeleteDirectory
        fs.DeleteDirectory("/test/test1/test2/test3", false);
        Assert.IsFalse(fs.DirectoryExists("/test/test1/test2/test3"));
        Assert.IsTrue(fs.DirectoryExists("/test/test1/test2"));
        Assert.IsTrue(fs.DirectoryExists("/test/test1"));
        Assert.IsTrue(fs.DirectoryExists("/test"));

        // Test MoveDirectory
        fs.MoveDirectory("/test", "/test2");
        Assert.IsTrue(fs.DirectoryExists("/test2/test1/test2"));
        Assert.IsTrue(fs.DirectoryExists("/test2/test1"));
        Assert.IsTrue(fs.DirectoryExists("/test2"));

        // Test MoveDirectory to sub directory
        fs.CreateDirectory("/testsub");
        Assert.IsTrue(fs.DirectoryExists("/testsub"));
        fs.MoveDirectory("/test2", "/testsub/testx");
        Assert.IsFalse(fs.DirectoryExists("/test2"));
        Assert.IsTrue(fs.DirectoryExists("/testsub/testx/test1/test2"));
        Assert.IsTrue(fs.DirectoryExists("/testsub/testx/test1"));
        Assert.IsTrue(fs.DirectoryExists("/testsub/testx"));

        // Test DeleteDirectory - recursive
        fs.DeleteDirectory("/testsub", true);
        Assert.IsFalse(fs.DirectoryExists("/testsub/testx/test1/test2"));
        Assert.IsFalse(fs.DirectoryExists("/testsub/testx/test1"));
        Assert.IsFalse(fs.DirectoryExists("/testsub/testx"));
        Assert.IsFalse(fs.DirectoryExists("/testsub"));
    }

    [TestMethod]
    public void TestDirectoryExceptions()
    {
        Assert.Throws<DirectoryNotFoundException>(() => fs.DeleteDirectory("/dir", true));

        Assert.Throws<DirectoryNotFoundException>(() => fs.MoveDirectory("/dir1", "/dir2"));

        fs.CreateDirectory("/dir1");
        Assert.Throws<UnauthorizedAccessException>(() => fs.DeleteFile("/dir1"));
        Assert.Throws<IOException>(() => fs.MoveDirectory("/dir1", "/dir1"));

        fs.WriteAllText("/toto.txt", "test");
        Assert.Throws<IOException>(() => fs.CreateDirectory("/toto.txt"));

        if (IsWindows)
        {
            Assert.Throws<IOException>(() => fs.DeleteDirectory("/toto.txt", true));
        }

        Assert.Throws<IOException>(() => fs.MoveDirectory("/toto.txt", "/test"));

        fs.CreateDirectory("/dir2");
        Assert.Throws<IOException>(() => fs.MoveDirectory("/dir1", "/dir2"));

        if (IsWindows)
        {
            // Linux allows modifications on directories while they are readonly.
            fs.SetAttributes("/dir1", FileAttributes.Directory | FileAttributes.ReadOnly);
            Assert.Throws<IOException>(() => fs.DeleteDirectory("/dir1", true));
        }
    }

    [TestMethod]
    public void TestFile()
    {
        // Test CreateFile/OpenFile
        var stream = fs.CreateFile("/toto.txt");
        var writer = new StreamWriter(stream);
        var originalContent = "This is the content";
        writer.Write(originalContent);
        writer.Flush();
        stream.Dispose();

        // Test FileExists
        Assert.IsFalse(fs.FileExists(null));
        Assert.IsFalse(fs.FileExists("/titi.txt"));
        Assert.IsTrue(fs.FileExists("/toto.txt"));

        // ReadAllText
        var content = fs.ReadAllText("/toto.txt");
        AssertEx.AreEqual(originalContent, content);

        // sleep for creation time comparison
        Thread.Sleep(16);

        // Test CopyFile
        fs.CopyFile("/toto.txt", "/titi.txt", true);
        Assert.IsTrue(fs.FileExists("/toto.txt"));
        Assert.IsTrue(fs.FileExists("/titi.txt"));
        content = fs.ReadAllText("/titi.txt");
        AssertEx.AreEqual(originalContent, content);
        
        // Test Attributes/Times
        Assert.IsTrue(fs.GetFileLength("/toto.txt") > 0);
        AssertEx.AreEqual(fs.GetFileLength("/toto.txt"), fs.GetFileLength("/titi.txt"));
        AssertEx.AreEqual(fs.GetAttributes("/toto.txt"), fs.GetAttributes("/titi.txt"));
        if (IsWindows) AssertEx.AreNotEqual(fs.GetCreationTime("/toto.txt"), fs.GetCreationTime("/titi.txt"));
        // Because we read titi.txt just before, access time must be different
        // Following test is disabled as it seems unstable with NTFS?
        // AssertEx.AreNotEqual(fs.GetLastAccessTime("/toto.txt"), fs.GetLastAccessTime("/titi.txt"));
        AssertEx.AreEqual(fs.GetLastWriteTime("/toto.txt"), fs.GetLastWriteTime("/titi.txt"));

        if (IsWindows)
        {
            var creationTime = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Local);
            fs.SetCreationTime("/toto.txt", creationTime);
            AssertEx.AreEqual(creationTime, fs.GetCreationTime("/toto.txt"));
        }

        var lastWriteTime = new DateTime(2010, 1, 1, 0, 0, 0, DateTimeKind.Local);
        fs.SetLastWriteTime("/toto.txt", lastWriteTime);
        AssertEx.AreEqual(lastWriteTime, fs.GetLastWriteTime("/toto.txt"));

        var lastAccessTime = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Local);
        fs.SetLastAccessTime("/toto.txt", lastAccessTime);
        AssertEx.AreEqual(lastAccessTime, fs.GetLastAccessTime("/toto.txt"));

        if (IsWindows)
        {
            AssertEx.AreNotEqual(fs.GetCreationTime("/toto.txt"), fs.GetCreationTime("/titi.txt"));
            AssertEx.AreNotEqual(fs.GetLastAccessTime("/toto.txt"), fs.GetLastAccessTime("/titi.txt"));
            AssertEx.AreNotEqual(fs.GetLastWriteTime("/toto.txt"), fs.GetLastWriteTime("/titi.txt"));
        }

        // Test MoveFile
        fs.MoveFile("/toto.txt", "/tata.txt");
        Assert.IsFalse(fs.FileExists("/toto.txt"));
        Assert.IsTrue(fs.FileExists("/tata.txt"));
        Assert.IsTrue(fs.FileExists("/titi.txt"));
        content = fs.ReadAllText("/tata.txt");
        AssertEx.AreEqual(originalContent, content);

        // Test Enumerate file
        var files = fs.EnumerateFiles("/").Select(p => p.FullName).ToList();
        files.Sort();
        AssertEx.AreEqual(new List<string>() {"/tata.txt", "/titi.txt"}, files);

        var dirs = fs.EnumerateDirectories("/").Select(p => p.FullName).ToList();
        AssertEx.Empty(dirs);

        // Check ReplaceFile
        var originalContent2 = "this is a content2";
        fs.WriteAllText("/tata.txt", originalContent2);
        fs.ReplaceFile("/tata.txt", "/titi.txt", "/titi.bak.txt", true);
        Assert.IsFalse(fs.FileExists("/tata.txt"));
        Assert.IsTrue(fs.FileExists("/titi.txt"));
        Assert.IsTrue(fs.FileExists("/titi.bak.txt"));
        content = fs.ReadAllText("/titi.txt");
        AssertEx.AreEqual(originalContent2, content);
        content = fs.ReadAllText("/titi.bak.txt");
        AssertEx.AreEqual(originalContent, content);

        // Check File ReadOnly
        if (IsWindows)
        {
            // Linux allows modifications on files while they are readonly.
            fs.SetAttributes("/titi.txt", FileAttributes.ReadOnly);
            Assert.Throws<UnauthorizedAccessException>(() => fs.DeleteFile("/titi.txt"));
            Assert.Throws<UnauthorizedAccessException>(() => fs.CopyFile("/titi.bak.txt", "/titi.txt", true));
            Assert.Throws<UnauthorizedAccessException>(() => fs.OpenFile("/titi.txt", FileMode.Open, FileAccess.ReadWrite));
            fs.SetAttributes("/titi.txt", FileAttributes.Normal);
        }

        // Delete File
        fs.DeleteFile("/titi.txt");
        Assert.IsFalse(fs.FileExists("/titi.txt"));
        fs.DeleteFile("/titi.bak.txt");
        Assert.IsFalse(fs.FileExists("/titi.bak.txt"));
    }

    [TestMethod]
    public void TestMoveFileDifferentDirectory()
    {
        fs.WriteAllText("/toto.txt", "content");

        fs.CreateDirectory("/dir");

        fs.MoveFile("/toto.txt", "/dir/titi.txt");

        Assert.IsFalse(fs.FileExists("/toto.txt"));
        Assert.IsTrue(fs.FileExists("/dir/titi.txt"));

        AssertEx.AreEqual("content", fs.ReadAllText("/dir/titi.txt"));
    }

    [TestMethod]
    public void TestMoveFileWithDirectorySource()
    {
        fs.CreateDirectory("/dir1/sub");
        fs.CreateDirectory("/dir2");

        Assert.Throws<FileNotFoundException>(() => fs.MoveFile("/dir1", "/dir3"));
        Assert.Throws<FileNotFoundException>(() => fs.MoveFile("/dir1", "/dir2/dir1"));

        // Run on another thread so that a lock waiting on itself fails the test instead of blocking it
        var sameTask = System.Threading.Tasks.Task.Run(() => Assert.Throws<FileNotFoundException>(() => fs.MoveFile("/dir1", "/dir1")));
        Assert.IsTrue(sameTask.Wait(TimeSpan.FromSeconds(10)), "MoveFile with the same directory as source and destination did not return");

        Assert.IsTrue(fs.DirectoryExists("/dir1/sub"));
        Assert.IsFalse(fs.DirectoryExists("/dir3"));
        Assert.IsFalse(fs.DirectoryExists("/dir2/dir1"));
    }

    [TestMethod]
    public void TestReplaceFileDifferentDirectory()
    {
        fs.WriteAllText("/toto.txt", "content");

        fs.CreateDirectory("/dir");
        fs.WriteAllText("/dir/tata.txt", "content2");

        fs.CreateDirectory("/dir2");

        fs.ReplaceFile("/toto.txt", "/dir/tata.txt", "/dir2/titi.txt", true);
        Assert.IsTrue(fs.FileExists("/dir/tata.txt"));
        Assert.IsTrue(fs.FileExists("/dir2/titi.txt"));

        AssertEx.AreEqual("content", fs.ReadAllText("/dir/tata.txt"));
        AssertEx.AreEqual("content2", fs.ReadAllText("/dir2/titi.txt"));

        fs.ReplaceFile("/dir/tata.txt", "/dir2/titi.txt", "/titi.txt", true);
        Assert.IsFalse(fs.FileExists("/dir/tata.txt"));
        Assert.IsTrue(fs.FileExists("/dir2/titi.txt"));
        Assert.IsTrue(fs.FileExists("/titi.txt"));
    }

    [TestMethod]
    public void TestOpenFileAppend()
    {
        fs.AppendAllText("/toto.txt", "content");
        Assert.IsTrue(fs.FileExists("/toto.txt"));
        AssertEx.AreEqual("content", fs.ReadAllText("/toto.txt"));

        fs.AppendAllText("/toto.txt", "content");
        Assert.IsTrue(fs.FileExists("/toto.txt"));
        AssertEx.AreEqual("contentcontent", fs.ReadAllText("/toto.txt"));
    }

    [TestMethod]
    public void TestOpenFileTruncate()
    {
        fs.WriteAllText("/toto.txt", "content");
        Assert.IsTrue(fs.FileExists("/toto.txt"));
        AssertEx.AreEqual("content", fs.ReadAllText("/toto.txt"));

        var stream = fs.OpenFile("/toto.txt", FileMode.Truncate, FileAccess.Write);
        stream.Dispose();
        AssertEx.AreEqual<long>(0, fs.GetFileLength("/toto.txt"));
        AssertEx.AreEqual("", fs.ReadAllText("/toto.txt"));
    }

    [TestMethod]
    public void TestFileExceptions()
    {
        fs.CreateDirectory("/dir1");

        Assert.Throws<FileNotFoundException>(() => fs.GetFileLength("/toto.txt"));
        Assert.Throws<FileNotFoundException>(() => fs.CopyFile("/toto.txt", "/toto.bak.txt", true));
        Assert.Throws<UnauthorizedAccessException>(() => fs.CopyFile("/dir1", "/toto.bak.txt", true));
        Assert.Throws<FileNotFoundException>(() => fs.MoveFile("/toto.txt", "/titi.txt"));
        // If the file to be deleted does not exist, no exception is thrown.
        fs.DeleteFile("/toto.txt");
        Assert.Throws<FileNotFoundException>(() => fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read));
        Assert.Throws<FileNotFoundException>(() => fs.OpenFile("/toto.txt", FileMode.Truncate, FileAccess.Write));

        Assert.Throws<FileNotFoundException>(() => fs.GetFileLength("/dir1/toto.txt"));
        Assert.Throws<FileNotFoundException>(() => fs.CopyFile("/dir1/toto.txt", "/toto.bak.txt", true));
        Assert.Throws<FileNotFoundException>(() => fs.MoveFile("/dir1/toto.txt", "/titi.txt"));
        // If the file to be deleted does not exist, no exception is thrown.
        fs.DeleteFile("/dir1/toto.txt");
        Assert.Throws<FileNotFoundException>(() => fs.OpenFile("/dir1/toto.txt", FileMode.Open, FileAccess.Read));

        fs.WriteAllText("/toto.txt", "yo");
        fs.CopyFile("/toto.txt", "/titi.txt", false);
        fs.CopyFile("/toto.txt", "/titi.txt", true);

        Assert.Throws<FileNotFoundException>(() => fs.GetFileLength("/dir1"));

        var defaultTime = new DateTime(1601, 01, 01, 0, 0, 0, DateTimeKind.Utc).ToLocalTime();
        AssertEx.AreEqual(defaultTime,fs.GetCreationTime("/dest"));
        AssertEx.AreEqual(defaultTime, fs.GetLastWriteTime("/dest"));
        AssertEx.AreEqual(defaultTime, fs.GetLastAccessTime("/dest"));

        if (IsWindows)
        {
            using (var stream1 = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.Throws<IOException>(() =>
                {
                    using (var stream2 = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                    {
                    }
                });
            }
        }

        Assert.Throws<UnauthorizedAccessException>(() => fs.OpenFile("/dir1", FileMode.Open, FileAccess.Read));
        Assert.Throws<DirectoryNotFoundException>(() => fs.OpenFile("/dir/toto.txt", FileMode.Open, FileAccess.Read));
        Assert.Throws<DirectoryNotFoundException>(() => fs.CopyFile("/toto.txt", "/dest/toto.txt", true));
        Assert.Throws<IOException>(() => fs.CopyFile("/toto.txt", "/titi.txt", false));
        if (IsWindows) Assert.Throws<IOException>(() => fs.CopyFile("/toto.txt", "/dir1", true));
        Assert.Throws<DirectoryNotFoundException>(() => fs.MoveFile("/toto.txt", "/dest/toto.txt"));

        fs.WriteAllText("/titi.txt", "yo2");
        Assert.Throws<IOException>(() => fs.MoveFile("/toto.txt", "/titi.txt"));

        Assert.Throws<FileNotFoundException>(() => fs.ReplaceFile("/1.txt", "/1.txt", default(UPath), true));
        Assert.Throws<FileNotFoundException>(() => fs.ReplaceFile("/1.txt", "/2.txt", "/1.txt", true));
        Assert.Throws<FileNotFoundException>(() => fs.ReplaceFile("/1.txt", "/2.txt", "/2.txt", true));
        Assert.Throws<FileNotFoundException>(() => fs.ReplaceFile("/1.txt", "/2.txt", "/3.txt", true));
        Assert.Throws<FileNotFoundException>(() => fs.ReplaceFile("/toto.txt", "/dir/2.txt", "/3.txt", true));
        Assert.Throws<FileNotFoundException>(() => fs.ReplaceFile("/toto.txt", "/2.txt", "/3.txt", true));
        Assert.Throws<FileNotFoundException>(() => fs.ReplaceFile("/toto.txt", "/2.txt", "/toto.txt", true));

        // Not same behavior in Physical vs Memory
        if (fs is MemoryFileSystem)
        {
            Assert.Throws<DirectoryNotFoundException>(() => fs.ReplaceFile("/toto.txt", "/titi.txt", "/dir/3.txt", true));

            fs.WriteAllText("/tata.txt", "yo3");
            Assert.IsTrue(fs.FileExists("/tata.txt"));
            fs.ReplaceFile("/toto.txt", "/titi.txt", "/tata.txt", true);
            // TODO: check that tata.txt was correctly removed
        }
    }

    [TestMethod]
    public virtual void TestDirectoryDeleteAndOpenFileOnWindows()
    {
        fs.CreateDirectory("/dir");
        fs.WriteAllText("/dir/toto.txt", "content");
        var stream = fs.OpenFile("/dir/toto.txt", FileMode.Open, FileAccess.Read);

        Assert.Throws<IOException>(() => fs.DeleteFile("/dir/toto.txt"));
        Assert.Throws<IOException>(() => fs.DeleteDirectory("/dir", true));

        stream.Dispose();
        fs.SetAttributes("/dir/toto.txt", FileAttributes.ReadOnly);
        Assert.Throws<UnauthorizedAccessException>(() => fs.DeleteDirectory("/dir", true));
        fs.SetAttributes("/dir/toto.txt", FileAttributes.Normal);
        fs.DeleteDirectory("/dir", true);

        var entries = fs.EnumeratePaths("/").ToList();
        AssertEx.Empty(entries);
    }

    [TestMethod]
    public void TestOpenFileMultipleRead()
    {
        fs.WriteAllText("/toto.txt", "content");

        Assert.IsTrue(fs.FileExists("/toto.txt"));

        using (var tmp = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read))
        {
             Assert.Throws<IOException>(() => fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read, FileShare.Read));
        }

        var stream1 = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read, FileShare.Read);
        var stream2 = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read, FileShare.Read);

        stream1.ReadByte();
        AssertEx.AreEqual<long>(1, stream1.Position);

        stream2.ReadByte();
        stream2.ReadByte();
        AssertEx.AreEqual<long>(2, stream2.Position);

        stream1.Dispose();
        stream2.Dispose();

        // We try to write back on the same file after closing
        fs.WriteAllText("/toto.txt", "content2");
    }

    [TestMethod]
    public void TestOpenFileReadAndWriteFail()
    {
        fs.WriteAllText("/toto.txt", "content");

        Assert.IsTrue(fs.FileExists("/toto.txt"));

        var stream1 = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read);

        stream1.ReadByte();
        AssertEx.AreEqual<long>(1, stream1.Position);

        // We try to write back on the same file before closing
        Assert.Throws<IOException>(() => fs.WriteAllText("/toto.txt", "content2"));

        // Make sure that checking for a file exists or directory exists doesn't throw an exception "being used"
        Assert.IsTrue(fs.FileExists("/toto.txt"));
        Assert.IsFalse(fs.DirectoryExists("/toto.txt"));

        stream1.Dispose();
    }

    [TestMethod]
    public void TestOpenFileReadAndWriteShared()
    {
        using (var stream1 = fs.OpenFile("/toto.txt", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
        using (var stream2 = fs.OpenFile("/toto.txt", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            var buffer = Encoding.UTF8.GetBytes("abc");
            stream1.Write(buffer, 0, buffer.Length);
            stream1.Flush();

            buffer = Encoding.UTF8.GetBytes("d");
            stream2.Position = 1;
            stream2.Write(buffer, 0, buffer.Length);
            stream2.Flush();
        }

        var content = fs.ReadAllText("/toto.txt");
        AssertEx.AreEqual("adc", content);
    }

    [TestMethod]
    public void TestOpenFileReadAndWriteShared2()
    {
        fs.WriteAllText("/toto.txt", "content");
        // No exceptions
        using (var stream1 = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            using (var stream2 = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read, FileShare.Read))
            {
            }
        }
        var content = fs.ReadAllText("/toto.txt");
        AssertEx.AreEqual("content", content);
    }

    [TestMethod]
    public void TestCopyFileToSameFile()
    {
        fs.WriteAllText("/toto.txt", "content");
        Assert.Throws<IOException>(() => fs.CopyFile("/toto.txt", "/toto.txt", true));
        Assert.Throws<IOException>(() => fs.CopyFile("/toto.txt", "/toto.txt", false));

        fs.CreateDirectory("/dir");

        fs.WriteAllText("/dir/toto.txt", "content");
        Assert.Throws<IOException>(() => fs.CopyFile("/dir/toto.txt", "/dir/toto.txt", true));
        Assert.Throws<IOException>(() => fs.CopyFile("/dir/toto.txt", "/dir/toto.txt", false));
    }

    [TestMethod]
    public void TestEnumeratePaths()
    {
        fs.CreateDirectory("/dir1/a/b");
        fs.CreateDirectory("/dir1/a1");
        fs.CreateDirectory("/dir2/c");
        fs.CreateDirectory("/dir3");

        fs.WriteAllText("/dir1/a/file10.txt", "content10");
        fs.WriteAllText("/dir1/a1/file11.txt", "content11");
        fs.WriteAllText("/dir2/file20.txt", "content20");

        fs.WriteAllText("/file01.txt", "content1");
        fs.WriteAllText("/file02.txt", "content2");

        var entries = fs.EnumeratePaths("/", "*", SearchOption.AllDirectories, SearchTarget.Both).ToList<UPath>();
        entries.Sort();

        AssertEx.AreEqual(new List<UPath>()
            {
                "/dir1",
                "/dir1/a",
                "/dir1/a/b",
                "/dir1/a/file10.txt",
                "/dir1/a1",
                "/dir1/a1/file11.txt",
                "/dir2",
                "/dir2/c",
                "/dir2/file20.txt",
                "/dir3",
                "/file01.txt",
                "/file02.txt",
            }
            , entries);


        var folders = fs.EnumeratePaths("/", "*", SearchOption.AllDirectories, SearchTarget.Directory).ToList<UPath>();
        folders.Sort();

        AssertEx.AreEqual(new List<UPath>()
            {
                "/dir1",
                "/dir1/a",
                "/dir1/a/b",
                "/dir1/a1",
                "/dir2",
                "/dir2/c",
                "/dir3",
            }
            , folders);


        var files = fs.EnumeratePaths("/", "*", SearchOption.AllDirectories, SearchTarget.File).ToList<UPath>();
        files.Sort();

        AssertEx.AreEqual(new List<UPath>()
            {
                "/dir1/a/file10.txt",
                "/dir1/a1/file11.txt",
                "/dir2/file20.txt",
                "/file01.txt",
                "/file02.txt",
            }
            , files);


        folders = fs.EnumeratePaths("/dir1", "a", SearchOption.AllDirectories, SearchTarget.Directory).ToList<UPath>();
        folders.Sort();
        AssertEx.AreEqual(new List<UPath>()
            {
                "/dir1/a",
            }
            , folders);


        files = fs.EnumeratePaths("/dir1", "file1?.txt", SearchOption.AllDirectories, SearchTarget.File).ToList<UPath>();
        files.Sort();

        AssertEx.AreEqual(new List<UPath>()
            {
                "/dir1/a/file10.txt",
                "/dir1/a1/file11.txt",
            }
            , files);

        files = fs.EnumeratePaths("/", "file?0.txt", SearchOption.AllDirectories, SearchTarget.File).ToList<UPath>();
        files.Sort();

        AssertEx.AreEqual(new List<UPath>()
            {
                "/dir1/a/file10.txt",
                "/dir2/file20.txt",
            }
            , files);
    }

    [TestMethod]
    public void TestMultithreaded()
    {
        fs.CreateDirectory("/dir1");
        fs.WriteAllText("/toto.txt", "content");

        const int CountTest = 200;

        var thread1 = new Thread(() =>
        {
            for (int i = 0; i < CountTest; i++)
            {
                fs.CopyFile("/toto.txt", "/titi.txt", true);
                fs.MoveFile("/titi.txt", "/tata.txt");
                fs.MoveFile("/tata.txt", "/dir1/tata.txt");

                if (fs.FileExists("/dir1/tata.txt"))
                {
                    fs.DeleteFile("/dir1/tata.txt");
                }
            }
        });
        var thread2 = new Thread(() =>
        {
            for (int i = 0; i < CountTest; i++)
            {
                fs.EnumeratePaths("/").ToList();
            }
        });

        var thread3 = new Thread(() =>
        {
            for (int i = 0; i < CountTest; i++)
            {
                fs.CreateDirectory("/dir2");
                fs.MoveDirectory("/dir2", "/dir1/dir3");
                fs.DeleteDirectory("/dir1/dir3", true);

                fs.CreateFile("/0.txt").Dispose();
                fs.DeleteFile("/0.txt");
            }
        });

        thread1.Start();
        thread2.Start();
        thread3.Start();

        thread1.Join();
        thread2.Join();
        thread3.Join();

        fs.DeleteDirectory("/dir1", true);
        fs.DeleteFile("/toto.txt");
    }

    [TestMethod]
    public void TestOpenFileAppendAndRead()
    {
        fs.WriteAllText("/toto.txt", "content");

        Assert.Throws<ArgumentException>(() =>
        {
            using (var stream = fs.OpenFile("/toto.txt", FileMode.Append, FileAccess.Read))
            {
            }
        });
    }

    [TestMethod]
    public void TestOpenFileCreateNewAlreadyExist()
    {
        fs.WriteAllText("/toto.txt",  "content");

        Assert.Throws<IOException>(() =>
        {
            using (var stream = fs.OpenFile("/toto.txt", FileMode.CreateNew, FileAccess.Write))
            {
            }
        });

        Assert.Throws<IOException>(() =>
        {
            using (var stream = fs.OpenFile("/toto.txt", FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
            {
            }
        });
    }

    [TestMethod]
    public void TestOpenFileCreate()
    {
        fs.WriteAllText("/toto.txt", "content");

        using (var stream = fs.OpenFile("/toto.txt", FileMode.Create, FileAccess.Write))
        {
        }

        AssertEx.AreEqual(0, fs.GetFileLength("/toto.txt"));
    }

    [TestMethod]
    public void TestMoveDirectorySubFolderFail()
    {
        fs.CreateDirectory("/dir");
        fs.CreateDirectory("/dir/dir1");

        Assert.Throws<IOException>(() => fs.MoveDirectory("/dir", "/dir/dir1/dir2"));
    }

    [TestMethod]
    public void TestReplaceFileSameFileFail()
    {
        fs.WriteAllText("/toto.txt", "content");
        Assert.Throws<IOException>(() => fs.ReplaceFile("/toto.txt", "/toto.txt", null, true));

        fs.WriteAllText("/tata.txt", "content2");

        Assert.Throws<IOException>(() => fs.ReplaceFile("/toto.txt", "/tata.txt", "/toto.txt", true));
    }

    [TestMethod]
    public void TestStreamSeek()
    {
        //                            0123456
        fs.WriteAllText("/toto.txt", "content", Encoding.ASCII);

        using (var stream = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.Read))
        {
            stream.Seek(0, SeekOrigin.Begin);
            AssertEx.AreEqual((byte) 'c', stream.ReadByte());
            AssertEx.AreEqual((byte) 'o', stream.ReadByte());

            stream.Seek(3, SeekOrigin.Begin);
            AssertEx.AreEqual((byte) 't', stream.ReadByte());

            stream.Seek(1, SeekOrigin.Current);
            AssertEx.AreEqual((byte) 'n', stream.ReadByte());

            stream.Seek(-3, SeekOrigin.End);
            AssertEx.AreEqual((byte) 'e', stream.ReadByte());

            Assert.Throws<IOException>(() => stream.Seek(-1, SeekOrigin.Begin));
            Assert.Throws<ArgumentOutOfRangeException>(() => stream.Position = -1);
            stream.Position = 0;
            AssertEx.AreEqual((byte) 'c', stream.ReadByte());
        }
    }

    [TestMethod]
    public void TestDispose()
    {
        fs.WriteAllText("/toto.txt", "content");
        var stream = fs.OpenFile("/toto.txt", FileMode.Open, FileAccess.ReadWrite);
        stream.Dispose();
        stream.Dispose();

        Assert.Throws<ObjectDisposedException>(() => stream.ReadByte());
        Assert.Throws<ObjectDisposedException>(() => stream.WriteByte(1));
        Assert.Throws<ObjectDisposedException>(() => stream.Position);
        Assert.IsFalse(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
        Assert.IsFalse(stream.CanWrite);
        Assert.Throws<ObjectDisposedException>(() => stream.Flush());
        Assert.Throws<ObjectDisposedException>(() => stream.Length);
        Assert.Throws<ObjectDisposedException>(() => stream.SetLength(0));
        Assert.Throws<ObjectDisposedException>(() => stream.Seek(0, SeekOrigin.Begin));
    }

    [TestMethod]
    public void TestDeleteDirectoryNonEmpty()
    {
        fs.CreateDirectory("/dir/dir1");
        Assert.Throws<IOException>(() => fs.DeleteDirectory("/dir", false));
    }

    [TestMethod]
    public void TestInvalidCharacter()
    {
        Assert.Throws<NotSupportedException>(() => fs.CreateDirectory("/toto/ta:ta"));
    }

    [TestMethod]
    public void TestFileAttributes()
    {
        fs.WriteAllText("/toto.txt", "content");
        fs.SetAttributes("/toto.txt", 0);
        AssertEx.AreEqual(FileAttributes.Normal, fs.GetAttributes("/toto.txt"));

        fs.CreateDirectory("/dir");
        fs.SetAttributes("/dir", 0);
        AssertEx.AreEqual(FileAttributes.Directory, fs.GetAttributes("/dir"));
    }
}

