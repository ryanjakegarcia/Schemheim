using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintTagsTests
    {
        private static PieceEntry Piece(string name, float x = 0, float z = 0) =>
            PieceEntry.FromBlueprint($"{name};Building;{x};0;{z};0;0;0;1;;1;1;1");

        private static PieceEntry[] Pieces(string name, int count) =>
            Enumerable.Range(0, count).Select(i => Piece(name, i % 4, i / 4 % 4)).ToArray();

        [TestMethod]
        public void MaterialFamiliesComeFromThePrefixTable()
        {
            Assert.AreEqual("wood", BlueprintTags.MaterialFamily("wood_wall_half"));
            Assert.AreEqual("wood", BlueprintTags.MaterialFamily("woodwall"));
            Assert.AreEqual("stone", BlueprintTags.MaterialFamily("Stone_Floor_2x2"));
            Assert.AreEqual("iron", BlueprintTags.MaterialFamily("woodiron_beam"));
            Assert.AreEqual("iron", BlueprintTags.MaterialFamily("iron_grate"));
            Assert.AreEqual("darkwood", BlueprintTags.MaterialFamily("darkwood_roof"));
            Assert.AreEqual("blackmarble", BlueprintTags.MaterialFamily("blackmarble_column_1"));
            Assert.AreEqual("grausten", BlueprintTags.MaterialFamily("Piece_grausten_wall_2x2"));
            Assert.IsNull(BlueprintTags.MaterialFamily("piece_chest_wood"));
            Assert.IsNull(BlueprintTags.MaterialFamily(""));
            Assert.IsNull(BlueprintTags.MaterialFamily(null));
        }

        [TestMethod]
        public void DominantMaterialNeedsAFifthOfThePieces()
        {
            Assert.AreEqual("stone", BlueprintTags.DominantMaterial(new[] { "stone_wall_1x1", "stone_floor", "wood_floor" }));
            // One wood piece among nine furniture pieces is below the 20% share.
            var mostlyFurniture = Enumerable.Repeat("piece_chair", 9).Append("wood_floor");
            Assert.IsNull(BlueprintTags.DominantMaterial(mostlyFurniture));
            Assert.AreEqual("wood", BlueprintTags.DominantMaterial(Enumerable.Repeat("piece_chair", 4).Append("wood_floor")));
            Assert.IsNull(BlueprintTags.DominantMaterial(new string[0]));
            Assert.IsNull(BlueprintTags.DominantMaterial(null));
        }

        [TestMethod]
        public void MaterialTiesGoToTheTableOrder()
        {
            Assert.AreEqual("darkwood", BlueprintTags.DominantMaterial(new[] { "wood_floor", "darkwood_beam" }));
            Assert.AreEqual("darkwood", BlueprintTags.DominantMaterial(new[] { "darkwood_beam", "wood_floor" }));
        }

        [TestMethod]
        public void SizeClassUsesCountAndFootprint()
        {
            Assert.AreEqual("small", BlueprintTags.SizeClass(1, 0));
            Assert.AreEqual("small", BlueprintTags.SizeClass(39, 15.9f));
            Assert.AreEqual("medium", BlueprintTags.SizeClass(40, 0));
            Assert.AreEqual("medium", BlueprintTags.SizeClass(5, 16));
            Assert.AreEqual("large", BlueprintTags.SizeClass(250, 0));
            Assert.AreEqual("large", BlueprintTags.SizeClass(5, 40));
            Assert.AreEqual("large", BlueprintTags.SizeClass(5, float.PositiveInfinity));
        }

        [TestMethod]
        public void HorizontalExtentIsTheLongerSide()
        {
            Assert.AreEqual(12f, BlueprintTags.HorizontalExtent(new[] { Piece("a", -2, 0), Piece("a", 10, 3) }));
            Assert.AreEqual(0f, BlueprintTags.HorizontalExtent(new[] { Piece("a", 5, 5) }));
            Assert.AreEqual(0f, BlueprintTags.HorizontalExtent(new PieceEntry[0]));
            Assert.AreEqual(0f, BlueprintTags.HorizontalExtent(null));
        }

        [TestMethod]
        public void FolderTagsAreEverySegmentButTheName()
        {
            CollectionAssert.AreEqual(new[] { "vikings", "great-halls" }, BlueprintTags.FolderTags("Vikings/Great Halls/Longhouse").ToArray());
            CollectionAssert.AreEqual(new string[0], BlueprintTags.FolderTags("Longhouse").ToArray());
            CollectionAssert.AreEqual(new string[0], BlueprintTags.FolderTags(null).ToArray());
            CollectionAssert.AreEqual(new[] { "a" }, BlueprintTags.FolderTags("/a//b").ToArray());
        }

        [TestMethod]
        public void DeriveCombinesSizeMaterialSnapCategoryAndFolders()
        {
            var tags = BlueprintTags.Derive(Pieces("stone_wall_1x1", 50), 2, "Castles/Keep", "Fortress");
            CollectionAssert.AreEqual(new[] { "medium", "stone", "snap", "fortress", "castles" }, tags.ToArray());
        }

        [TestMethod]
        public void DeriveSkipsWhatThePiecesDoNotShow()
        {
            CollectionAssert.AreEqual(new[] { "small" }, BlueprintTags.Derive(new[] { Piece("piece_bed") }, 0, "Bed").ToArray());
            CollectionAssert.AreEqual(new[] { "huts" }, BlueprintTags.Derive(new PieceEntry[0], 0, "huts/Hut").ToArray());
            CollectionAssert.AreEqual(new string[0], BlueprintTags.Derive((PieceEntry[])null, 0, null).ToArray());
        }

        [TestMethod]
        public void DeriveFromDocumentCountsSnapPoints()
        {
            Assert.IsTrue(BlueprintDocument.TryParse("Tower", new[] { "#SnapPoints", "0;0;0", "#Pieces", "wood_floor;Building;0;0;0;0;0;0;1;;1;1;1" },
                false, out var document, out var error), error);
            CollectionAssert.AreEqual(new[] { "small", "wood", "snap", "towers" }, BlueprintTags.Derive(document, "Towers/Tower").ToArray());
            CollectionAssert.AreEqual(new[] { "towers" }, BlueprintTags.Derive((BlueprintDocument)null, "Towers/Tower").ToArray());
        }

        [TestMethod]
        public void DeriveFromDocumentTagsItsCategoryHeader()
        {
            Assert.IsTrue(BlueprintDocument.TryParse("Hall", new[] { "#Name:Hall", "#Category:Great Halls", "#Pieces", "wood_floor;Building;0;0;0;0;0;0;1;;1;1;1" },
                false, out var document, out var error), error);
            Assert.AreEqual("Great Halls", document.Category);
            CollectionAssert.AreEqual(new[] { "small", "wood", "great-halls", "viking" }, BlueprintTags.Derive(document, "Viking/Hall").ToArray());
        }

        [TestMethod]
        public void FolderNamedLikeAnAutomaticTagIsListedOnce()
        {
            CollectionAssert.AreEqual(new[] { "small", "wood" }, BlueprintTags.Derive(new[] { Piece("wood_floor") }, 0, "Wood/Shed").ToArray());
        }

        [TestMethod]
        public void NormalizeLowersAndCleans()
        {
            Assert.AreEqual("great-hall", BlueprintTags.Normalize("  Great   Hall "));
            Assert.AreEqual("ældre", BlueprintTags.Normalize("Ældre!"));
            Assert.AreEqual("a_b-c", BlueprintTags.Normalize("a_b-c"));
            Assert.AreEqual("", BlueprintTags.Normalize("!!!"));
            Assert.AreEqual("", BlueprintTags.Normalize(null));
            Assert.AreEqual(BlueprintTags.MaxTagLength, BlueprintTags.Normalize(new string('x', 100)).Length);
        }

        [TestMethod]
        public void ParseSplitsOnSpacesAndCommasAndCapsTheCount()
        {
            CollectionAssert.AreEqual(new[] { "cosy", "coastal", "dock" }, BlueprintTags.Parse("Cosy, coastal;dock  cosy").ToArray());
            CollectionAssert.AreEqual(new string[0], BlueprintTags.Parse(null).ToArray());
            string many = string.Join(" ", Enumerable.Range(0, 30).Select(i => "t" + i));
            Assert.AreEqual(BlueprintUserTags.MaxTagsPerBlueprint, BlueprintTags.Parse(many).Count);
        }

        [TestMethod]
        public void CombineKeepsAutomaticTagsFirst()
        {
            CollectionAssert.AreEqual(new[] { "small", "wood", "cosy" }, BlueprintTags.Combine(new[] { "small", "wood" }, new[] { "wood", "cosy" }).ToArray());
            CollectionAssert.AreEqual(new[] { "cosy" }, BlueprintTags.Combine(null, new[] { "cosy" }).ToArray());
        }
    }

    [TestClass]
    public class BlueprintUserTagsTests
    {
        private string directory;
        [TestInitialize] public void Setup() { directory = Path.Combine(Path.GetTempPath(), "schemheim-tags-test-" + Guid.NewGuid()); Directory.CreateDirectory(directory); }
        [TestCleanup] public void Cleanup() => Directory.Delete(directory, true);

        private string TagFile => Path.Combine(directory, BlueprintUserTags.FileName);

        [TestMethod]
        public void MissingFileIsEmptyAndWritable()
        {
            var store = BlueprintUserTags.Load(directory, out var error);
            Assert.AreEqual("", error);
            Assert.IsFalse(store.ReadOnly);
            Assert.AreEqual(0, store.Count);
            Assert.AreEqual(0, store.For("anything").Count);
            Assert.AreEqual(0, store.For(null).Count);
        }

        [TestMethod]
        public void TagsRoundTrip()
        {
            var store = BlueprintUserTags.Load(directory, out _);
            Assert.IsTrue(store.TrySet("Halls/Longhouse", new[] { "Cosy", "Great Hall", "cosy" }, out var error), error);
            Assert.IsTrue(store.TrySet("Dock", new[] { "coastal" }, out error), error);
            CollectionAssert.AreEqual(new[] { "cosy", "great-hall" }, store.For("Halls/Longhouse").ToArray());
            Assert.IsFalse(File.Exists(TagFile + ".tmp"));

            var read = BlueprintUserTags.Load(directory, out error);
            Assert.AreEqual("", error);
            CollectionAssert.AreEqual(new[] { "cosy", "great-hall" }, read.For("Halls/Longhouse").ToArray());
            CollectionAssert.AreEqual(new[] { "coastal" }, read.For("Dock").ToArray());
            Assert.AreEqual(0, read.For("halls/longhouse").Count);
        }

        [TestMethod]
        public void EmptyTagsRemoveTheEntry()
        {
            var store = BlueprintUserTags.Load(directory, out _);
            Assert.IsTrue(store.TrySet("Dock", new[] { "coastal" }, out var error), error);
            Assert.IsTrue(store.TrySet("Dock", new[] { "  ", "!!" }, out error), error);
            Assert.AreEqual(0, store.Count);
            Assert.AreEqual(0, BlueprintUserTags.Load(directory, out _).Count);
        }

        [TestMethod]
        public void TooManyTagsAreCapped()
        {
            var store = BlueprintUserTags.Load(directory, out _);
            Assert.IsTrue(store.TrySet("Dock", Enumerable.Range(0, 40).Select(i => "t" + i), out var error), error);
            Assert.AreEqual(BlueprintUserTags.MaxTagsPerBlueprint, BlueprintUserTags.Load(directory, out _).For("Dock").Count);
        }

        [TestMethod]
        public void NeedsABlueprintName()
        {
            var store = BlueprintUserTags.Load(directory, out _);
            Assert.IsFalse(store.TrySet("", new[] { "x" }, out var error));
            Assert.AreNotEqual("", error);
            Assert.IsFalse(File.Exists(TagFile));
        }

        [TestMethod]
        public void CorruptFilesAreReportedAndNeverOverwritten()
        {
            foreach (string content in new[] { "{not json", "[1,2,3]", "{\"Version\":2,\"Names\":[],\"Tags\":[]}",
                "{\"Version\":1,\"Names\":[\"a\"],\"Tags\":[]}", "{\"Version\":1}", "", "null" })
            {
                File.WriteAllText(TagFile, content);
                var store = BlueprintUserTags.Load(directory, out var error);
                Assert.IsTrue(store.ReadOnly, content);
                Assert.AreNotEqual("", error, content);
                Assert.AreEqual(0, store.Count, content);
                Assert.IsFalse(store.TrySet("Dock", new[] { "coastal" }, out error), content);
                Assert.AreNotEqual("", error, content);
                Assert.AreEqual(content, File.ReadAllText(TagFile), content);
            }
        }

        [TestMethod]
        public void OversizedFilesAreNotRead()
        {
            File.WriteAllText(TagFile, new string(' ', BlueprintUserTags.MaxBytes + 1));
            var store = BlueprintUserTags.Load(directory, out var error);
            Assert.IsTrue(store.ReadOnly);
            StringAssert.Contains(error, "1 MB");
        }

        [TestMethod]
        public void HandEditedTagsAreCleanedOnLoad()
        {
            File.WriteAllText(TagFile, "{\"Version\":1,\"Names\":[\"Dock\",\"\",\"Empty\"],\"Tags\":[\"Coastal  PIER!\",\"x\",\"\"]}");
            var store = BlueprintUserTags.Load(directory, out var error);
            Assert.AreEqual("", error);
            CollectionAssert.AreEqual(new[] { "coastal", "pier" }, store.For("Dock").ToArray());
            Assert.AreEqual(1, store.Count);
        }

        [TestMethod]
        public void FailedWriteKeepsThePreviousFileAndTags()
        {
            var store = BlueprintUserTags.Load(directory, out _);
            Assert.IsTrue(store.TrySet("Dock", new[] { "coastal" }, out var error), error);
            string before = File.ReadAllText(TagFile);
            // A directory where the temporary file goes makes the write fail.
            Directory.CreateDirectory(TagFile + ".tmp");
            Assert.IsFalse(store.TrySet("Dock", new[] { "pier" }, out error));
            StringAssert.Contains(error, "preserved");
            Assert.AreEqual(before, File.ReadAllText(TagFile));
            CollectionAssert.AreEqual(new[] { "coastal" }, store.For("Dock").ToArray());
        }

        [TestMethod]
        public void UnreadableDirectoryGivesAnEmptyStore()
        {
            var store = BlueprintUserTags.Load("\0bad", out var error);
            Assert.IsNotNull(store);
            Assert.AreEqual(0, store.Count);
            Assert.AreNotEqual(null, error);
        }

        [TestMethod]
        public void AHandEditSinceLoadingIsNeverOverwritten()
        {
            var store = BlueprintUserTags.Load(directory, out var error);
            Assert.IsTrue(store.TrySet("Hut", new[] { "cosy" }, out error), error);
            Assert.IsTrue(store.TrySet("Hut", new[] { "cosy", "warm" }, out error), error);
            string edited = File.ReadAllText(TagFile).Replace("cosy warm", "cosy warm coastal");
            File.WriteAllText(TagFile, edited);
            File.SetLastWriteTimeUtc(TagFile, DateTime.UtcNow.AddMinutes(1));
            Assert.IsFalse(store.TrySet("Hall", new[] { "big" }, out error));
            StringAssert.Contains(error, "changed on disk");
            Assert.AreEqual(edited, File.ReadAllText(TagFile));
            var reloaded = BlueprintUserTags.Load(directory, out error);
            CollectionAssert.AreEqual(new[] { "cosy", "warm", "coastal" }, reloaded.For("Hut").ToArray());
            Assert.IsTrue(reloaded.TrySet("Hall", new[] { "big" }, out error), error);
        }

        [TestMethod]
        public void ATagFileCreatedSinceLoadingIsNeverOverwritten()
        {
            var store = BlueprintUserTags.Load(directory, out var error);
            File.WriteAllText(TagFile, "{\"Version\":1,\"Names\":[\"Hut\"],\"Tags\":[\"mine\"]}");
            Assert.IsFalse(store.TrySet("Hall", new[] { "big" }, out error));
            StringAssert.Contains(File.ReadAllText(TagFile), "mine");
        }
    }
}
