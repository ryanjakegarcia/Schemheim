using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class NewFileTests
    {
        // A full disk: the write fails, and so does the flush Dispose runs afterwards.
        private sealed class FullDisk : MemoryStream
        {
            public override void Write(byte[] buffer, int offset, int count) => throw new IOException("No space left on device");
            public override void Flush() => throw new IOException("No space left on device");
            protected override void Dispose(bool disposing) => throw new IOException("No space left on device");
        }

        [TestMethod]
        public void AFailedWriteStillRemovesTheFileWhenDisposeThrowsToo()
        {
            bool removed = false;
            Assert.ThrowsException<IOException>(() =>
                NewFile.WriteOrRemove(new FullDisk(), s => s.Write(new byte[10], 0, 10), () => removed = true));
            Assert.IsTrue(removed);
        }

        [TestMethod]
        public void AFailureThatOnlyShowsAtTheFinalFlushIsCaught()
        {
            bool removed = false;
            Assert.ThrowsException<IOException>(() => NewFile.WriteOrRemove(new FullDisk(), _ => { }, () => removed = true));
            Assert.IsTrue(removed);
        }

        [TestMethod]
        public void AGoodWriteKeepsTheFile()
        {
            string path = Path.Combine(Path.GetTempPath(), "schemheim-newfile-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                    NewFile.WriteLinesOrRemove(stream, path, new[] { "a", "b" }, new System.Text.UTF8Encoding(false), "\n");
                Assert.AreEqual("a\nb\n", File.ReadAllText(path));
            }
            finally { File.Delete(path); }
        }
    }
}
