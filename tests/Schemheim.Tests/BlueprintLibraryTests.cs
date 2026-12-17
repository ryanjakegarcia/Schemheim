using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintLibraryTests
    {
        private const string Floor = "wood_floor;Building;1;2;3;0;0;0;1;\"\";1;1;1";
        private string directory;
        [TestInitialize] public void Setup() => directory = Path.Combine(Path.GetTempPath(), "schemheim-library-test-" + Guid.NewGuid());
        [TestCleanup] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        private string Write(string relative, params string[] lines)
        {
            string path = Path.Combine(directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path, lines);
            return path;
        }

        [TestMethod]
        public void ListingCreatesAMissingFolder()
        {
            Assert.IsTrue(BlueprintLibrary.TryList(directory, out var files, out var error), error);
            Assert.AreEqual(0, files.Length);
            Assert.IsTrue(Directory.Exists(directory));
        }

        [TestMethod]
        public void ListingFindsBothFormatsInSubfoldersSortedWithoutCase()
        {
            Write("b.blueprint", Floor);
            Write("A.VBUILD", "wood_floor 0 0 0 1 0 0 0");
            Write("sub/c.Blueprint", Floor);
            Write("notes.txt", "ignore me");
            Write("d.blueprint.bak", Floor);
            Assert.IsTrue(BlueprintLibrary.TryList(directory, out var files, out var error), error);
            CollectionAssert.AreEqual(new[] { "A.VBUILD", "b.blueprint", "c.Blueprint" }, files.Select(Path.GetFileName).ToArray());
        }

        [TestMethod]
        public void AnUnreadableSubfolderIsSkippedNotTheWholeList()
        {
            if (OperatingSystem.IsWindows()) { Assert.Inconclusive("needs Unix permissions"); return; }
            Write("a.blueprint", Floor);
            Write("locked/b.blueprint", Floor);
            Write("open/c.blueprint", Floor);
            string locked = Path.Combine(directory, "locked");
            File.SetUnixFileMode(locked, UnixFileMode.None);
            try
            {
                if (Directory.EnumerateFileSystemEntries(locked).Any()) Assert.Inconclusive("running with permission to read anything");
            }
            catch (UnauthorizedAccessException) { }
            try
            {
                Assert.IsTrue(BlueprintLibrary.TryList(directory, out var files, out var error), error);
                CollectionAssert.AreEqual(new[] { "a.blueprint", "c.blueprint" }, files.Select(Path.GetFileName).ToArray());
                StringAssert.Contains(error, "1 folder");
            }
            finally { File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
        }

        [TestMethod]
        public void ListingAFileInsteadOfAFolderReportsTheProblem()
        {
            Directory.CreateDirectory(directory);
            string file = Write("file.blueprint", Floor);
            Assert.IsFalse(BlueprintLibrary.TryList(file, out var files, out var error));
            Assert.AreEqual(0, files.Length);
            StringAssert.Contains(error, "Cannot list blueprints");
        }

        [TestMethod]
        public void LoadingUsesTheFileNameAndExtensionToPickTheFormat()
        {
            string blueprint = Write("House.blueprint", "#Pieces", Floor);
            Assert.IsTrue(BlueprintLibrary.TryLoad(blueprint, out var document, out var error), error);
            Assert.AreEqual("House", document.Name);
            Assert.AreEqual(new Vector3(1, 2, 3), document.Pieces[0].GetPosition());

            string vbuild = Write("Tower.VBUILD", "wood_floor 0 0 0 1 4 5 6");
            Assert.IsTrue(BlueprintLibrary.TryLoad(vbuild, out document, out error), error);
            Assert.AreEqual("Tower", document.Name);
            Assert.AreEqual(new Vector3(4, 5, 6), document.Pieces[0].GetPosition());
        }

        [TestMethod]
        public void LoadingRefusesFilesOverEightMegabytes()
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "huge.blueprint");
            using (var stream = new FileStream(path, FileMode.CreateNew)) stream.SetLength(8 * 1024 * 1024 + 1);
            Assert.IsFalse(BlueprintLibrary.TryLoad(path, out var document, out var error));
            Assert.IsNull(document);
            StringAssert.Contains(error, "exceeds 8 MB");
        }

        [TestMethod]
        public void LoadingAMissingFileReportsItsName()
        {
            Assert.IsFalse(BlueprintLibrary.TryLoad(Path.Combine(directory, "gone.blueprint"), out _, out var error));
            StringAssert.Contains(error, "Cannot load gone.blueprint");
        }

        [TestMethod]
        public void CaptureRefusesUnsafeNames()
        {
            CaptureBounds.TryCreate(0, 0, 0, 4, 4, 4, out var box);
            foreach (string name in new[] { null, "", "   ", new string('a', 81), "a/b", "..", "a.b", "con:1", "tab\there" })
            {
                Assert.IsFalse(BlueprintLibrary.TryValidateCapture(name, box, out _, out var error), name);
                StringAssert.Contains(error, "Use a name of 1 to 80", name);
            }
        }

        [TestMethod]
        public void CaptureTrimsAnAcceptableName()
        {
            CaptureBounds.TryCreate(0, 0, 0, 4, 4, 4, out var box);
            Assert.IsTrue(BlueprintLibrary.TryValidateCapture("  Long house_2-b  ", box, out var trimmed, out var error), error);
            Assert.AreEqual("Long house_2-b", trimmed);
            Assert.IsTrue(BlueprintLibrary.TryValidateCapture(new string('a', 80), box, out _, out error), error);
        }

        [TestMethod]
        public void CaptureNeedsABoxWithVolume()
        {
            CaptureBounds.TryCreate(0, 0, 0, 4, 0, 4, out var flat);
            foreach (var box in new[] { null, flat })
            {
                Assert.IsFalse(BlueprintLibrary.TryValidateCapture("House", box, out _, out var error));
                StringAssert.Contains(error, "Select two corners with width, height and depth");
            }
        }

        private static PieceEntry[] Pieces(int count) => Enumerable.Range(0, count)
            .Select(i => new PieceEntry("wood_floor", "Building", new Vector3(i, 0, 0), Quaternion.identity, "", Vector3.one)).ToArray();

        [TestMethod]
        public void CapturedBlueprintLoadsBackWithItsPieces()
        {
            Assert.IsTrue(BlueprintLibrary.TryWriteCapture(directory, "House", Pieces(3), out var error), error);
            Assert.IsTrue(BlueprintLibrary.TryLoad(Path.Combine(directory, "House.blueprint"), out var document, out error), error);
            Assert.AreEqual("House", document.Name);
            Assert.AreEqual(3, document.Pieces.Count);
            Assert.AreEqual(new Vector3(2, 0, 0), document.Pieces[2].GetPosition());
        }

        [TestMethod]
        public void CopyLoadsBackWithPiecesAndSnapPoints()
        {
            var document = new BlueprintDocument("Hall", Pieces(2), new[] { SnapPointEntry.At(new Vector3(1, 0, -1)) });
            Assert.IsTrue(BlueprintLibrary.TryWriteCopy(directory, document, "mirrored", out var name, out var error), error);
            Assert.AreEqual("Hall mirrored", name);
            Assert.IsTrue(BlueprintLibrary.TryLoad(Path.Combine(directory, "Hall mirrored.blueprint"), out var loaded, out error), error);
            Assert.AreEqual("Hall mirrored", loaded.Name);
            Assert.AreEqual(2, loaded.Pieces.Count);
            Assert.AreEqual(new Vector3(1, 0, 0), loaded.Pieces[1].GetPosition());
            Assert.AreEqual("wood_floor", loaded.Pieces[1].name);
            Assert.AreEqual(new Vector3(1, 0, -1), loaded.SnapPoints.Single().Position);
        }

        [TestMethod]
        public void CopiesAreNumberedAndNeverOverwrite()
        {
            Write("Hall copy.blueprint", "keep");
            var document = new BlueprintDocument("Hall", Pieces(1));
            Assert.IsTrue(BlueprintLibrary.TryWriteCopy(directory, document, "copy", out var name, out var error), error);
            Assert.AreEqual("Hall copy 2", name);
            Assert.IsTrue(BlueprintLibrary.TryWriteCopy(directory, document, "copy", out name, out error), error);
            Assert.AreEqual("Hall copy 3", name);
            Assert.AreEqual("keep", File.ReadAllText(Path.Combine(directory, "Hall copy.blueprint")).Trim());
        }

        [TestMethod]
        public void CopyNamesAreSafeForFiles()
        {
            Assert.AreEqual("a b c", BlueprintLibrary.SafeName("a/b\\c"));
            Assert.AreEqual("My_House-2", BlueprintLibrary.SafeName("  My_House-2 "));
            Assert.AreEqual("Blueprint", BlueprintLibrary.SafeName("../.."));
            Assert.AreEqual("Blueprint", BlueprintLibrary.SafeName(null));
            Assert.AreEqual(64, BlueprintLibrary.SafeName(new string('x', 200)).Length);
        }

        [TestMethod]
        public void CaptureNeverOverwritesAnExistingBlueprint()
        {
            string existing = Write("House.blueprint", "#Pieces", Floor);
            Assert.IsFalse(BlueprintLibrary.TryWriteCapture(directory, "House", Pieces(2), out var error));
            StringAssert.Contains(error, "Existing files were not overwritten");
            CollectionAssert.AreEqual(new[] { "#Pieces", Floor }, File.ReadAllLines(existing));
        }

        [TestMethod]
        public void CaptureNeedsOneToTheMaximumPieces()
        {
            Assert.IsFalse(BlueprintLibrary.TryWriteCapture(directory, "Empty", Pieces(0), out var error));
            StringAssert.Contains(error, "Found 0 pieces");
            Assert.IsFalse(BlueprintLibrary.TryWriteCapture(directory, "Huge", Pieces(BlueprintDocument.MaxPieces + 1), out error));
            StringAssert.Contains(error, $"Found {BlueprintDocument.MaxPieces + 1} pieces");
            Assert.IsFalse(Directory.Exists(directory), "nothing is written for a refused capture");
        }

        [TestMethod]
        public void DisplayNamesKeepSubfoldersAndDropTheExtension()
        {
            Assert.AreEqual("hall", BlueprintLibrary.DisplayName(directory, Path.Combine(directory, "hall.blueprint")));
            Assert.AreEqual("viking/hall", BlueprintLibrary.DisplayName(directory, Path.Combine(directory, "viking", "hall.vbuild")));
            Assert.AreEqual("a/b/tower.v2", BlueprintLibrary.DisplayName(directory + Path.DirectorySeparatorChar,
                Path.Combine(directory, "a", "b", "tower.v2.blueprint")));
        }

        [TestMethod]
        public void DisplayNamesOutsideTheFolderAreJustTheFileName()
        {
            Assert.AreEqual("hall", BlueprintLibrary.DisplayName(directory, Path.Combine(Path.GetTempPath(), "elsewhere", "hall.blueprint")));
            Assert.AreEqual("hall", BlueprintLibrary.DisplayName(directory + "-other", Path.Combine(directory, "hall.blueprint")),
                "a folder whose name only starts the same is not the blueprint folder");
        }

        [TestMethod]
        public void SameNamesInDifferentSubfoldersFilterApart()
        {
            Write("castle/gate.blueprint", Floor);
            Write("farm/gate.blueprint", Floor);
            Assert.IsTrue(BlueprintLibrary.TryList(directory, out var files, out var error), error);
            var names = files.Select(file => BlueprintLibrary.DisplayName(directory, file)).ToList();
            CollectionAssert.AreEqual(new[] { "castle/gate", "farm/gate" }, names);
            CollectionAssert.AreEqual(new[] { "farm/gate" }, BlueprintFilter.Apply(names, name => name, "gate FARM").ToList());
        }

        [TestMethod]
        public void DisplayNamesKeepOddFileNames()
        {
            Assert.AreEqual("hall ", BlueprintLibrary.DisplayName(directory, Path.Combine(directory, "hall .blueprint")));
            Assert.AreEqual("old/.blueprint", BlueprintLibrary.DisplayName(directory, Path.Combine(directory, "old", ".blueprint")),
                "a file with no name before the extension still gets a label");
        }

        [TestMethod]
        public void DisplayNameOfABadPathIsTheFileName()
        {
            Assert.AreEqual("bad\0name", BlueprintLibrary.DisplayName(directory, Path.Combine(directory, "bad\0name.blueprint")));
        }

        [TestMethod]
        public void CopiesStopAtTheMaximumWithoutOverwriting()
        {
            Write("Hall copy.blueprint", "keep");
            for (int number = 2; number <= BlueprintLibrary.MaxCopies; number++) Write($"Hall copy {number}.blueprint", "keep");
            Assert.IsFalse(BlueprintLibrary.TryWriteCopy(directory, new BlueprintDocument("Hall", Pieces(1)), "copy", out var name, out var error));
            Assert.IsNull(name);
            StringAssert.Contains(error, $"{BlueprintLibrary.MaxCopies} copies");
            Assert.AreEqual(BlueprintLibrary.MaxCopies, Directory.GetFiles(directory).Length);
            Assert.AreEqual("keep", File.ReadAllText(Path.Combine(directory, $"Hall copy {BlueprintLibrary.MaxCopies}.blueprint")).Trim());
        }

        [TestMethod]
        public void TheLastFreeCopyNumberIsUsed()
        {
            Write("Hall copy.blueprint", "keep");
            for (int number = 2; number < BlueprintLibrary.MaxCopies; number++) Write($"Hall copy {number}.blueprint", "keep");
            Assert.IsTrue(BlueprintLibrary.TryWriteCopy(directory, new BlueprintDocument("Hall", Pieces(1)), "copy", out var name, out var error), error);
            Assert.AreEqual($"Hall copy {BlueprintLibrary.MaxCopies}", name);
        }
    }
}
