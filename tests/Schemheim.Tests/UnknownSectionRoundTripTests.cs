using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    // Rows under unknown # headers are skipped on load but kept as read, so copies and saved placements
    // round-trip sections newer than Schemheim (DEBT item 8).
    [TestClass]
    public class UnknownSectionRoundTripTests
    {
        private const string Floor = "wood_floor;Building;1;2;3;0;0;0;1;\"\";1;1;1";
        private string directory;
        [TestInitialize] public void Setup() => directory = Path.Combine(Path.GetTempPath(), "schemheim-unknown-test-" + Guid.NewGuid());
        [TestCleanup] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        private static BlueprintDocument Parse(params string[] lines)
        {
            Assert.IsTrue(BlueprintDocument.TryParse("file", lines, false, out var document, out var error), error);
            return document;
        }

        [TestMethod]
        public void UnknownSectionsAreKeptFromTheirHeaderLine()
        {
            var document = Parse("#Pieces", Floor, "#Floor2", "a;b", "#Pieces", Floor, "#Version:2", "  c  ", "# comment", "d");
            Assert.AreEqual(2, document.Pieces.Count);
            Assert.AreEqual(3, document.SkippedRows);
            CollectionAssert.AreEqual(new[] { "#Floor2", "a;b", "#Version:2", "  c  ", "d" }, document.UnknownLines.ToArray());
            Assert.IsTrue(document.UnknownKept);
        }

        [TestMethod]
        public void MetadataInsideAnUnknownSectionKeepsItsRowsUnderIt()
        {
            var document = Parse("#Pieces", Floor, "#Extra", "a", "#Name:n", "b");
            Assert.AreEqual("n", document.Name);
            CollectionAssert.AreEqual(new[] { "#Extra", "a", "b" }, document.UnknownLines.ToArray());
        }

        [TestMethod]
        public void RowsWithNoUnknownHeaderOfTheirOwnAreNotKept()
        {
            // Metadata after a terrain block skips the rows after it, but there is no header to write them under.
            var document = Parse("#Pieces", Floor, "#Terrain", "square;1", "#Name:n", "loose", "#Extra", "a");
            Assert.AreEqual(2, document.SkippedRows);
            Assert.AreEqual(0, document.UnknownLines.Count, "all or none");
            Assert.IsFalse(document.UnknownKept);
        }

        [TestMethod]
        public void ACopyWritesThemBackAfterTheTerrainAndReadsTheSame()
        {
            var document = Parse("#Thumbnail", "iVBORw0KGgo", "#Pieces", Floor, "#Terrain", "square;1", "#Floor2", Floor);
            var lines = document.Serialize().ToArray();
            CollectionAssert.AreEqual(new[] { "#Name:file", "#Pieces", document.Pieces[0].line, "#Terrain", "square;1", "#Thumbnail", "iVBORw0KGgo", "#Floor2", Floor }, lines);
            Assert.IsTrue(BlueprintLibrary.TryWriteCopy(directory, document, "copy", out var name, out var error), error);
            Assert.IsTrue(BlueprintLibrary.TryLoad(Path.Combine(directory, name + ".blueprint"), out var copy, out error), error);
            Assert.AreEqual(1, copy.Pieces.Count, "kept rows are not read back as pieces");
            Assert.AreEqual(2, copy.SkippedRows);
            CollectionAssert.AreEqual(document.UnknownLines.ToArray(), copy.UnknownLines.ToArray());
        }

        [TestMethod]
        public void ChangedPiecesKeepThemAndAMirrorDropsThem()
        {
            var document = Parse("#Pieces", Floor, Floor, "#Floor2", "a");
            var swapped = document.With(document.Name, document.Pieces.Take(1).ToList(), document.SnapPoints);
            CollectionAssert.AreEqual(new[] { "#Floor2", "a" }, swapped.UnknownLines.ToArray());
            Assert.AreEqual(1, swapped.SkippedRows);
            var mirrored = BlueprintMirror.Apply(document);
            Assert.AreEqual(0, mirrored.UnknownLines.Count);
            Assert.AreEqual(1, mirrored.SkippedRows);
            Assert.IsFalse(mirrored.UnknownKept);
            Assert.IsFalse(mirrored.Serialize().Contains("#Floor2"));
        }

        [TestMethod]
        public void PastTheLineLimitNoneAreKept()
        {
            var rows = Enumerable.Repeat("x", BlueprintDocument.MaxUnknownLines);
            Assert.IsFalse(Parse(new[] { "#Pieces", Floor, "#Extra" }.Concat(rows).ToArray()).UnknownKept);
            Assert.IsTrue(Parse(new[] { "#Pieces", Floor, "#Extra" }.Concat(rows.Skip(1)).ToArray()).UnknownKept);
        }
    }
}
