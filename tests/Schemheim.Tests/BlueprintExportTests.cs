using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintExportTests
    {
        private static readonly string[] Fixtures =
        {
            "Cabin_Metadata.blueprint", "Dock_BuildShare.vbuild", "Shed_V1_CommaDecimals.blueprint", "TestBox_V1.blueprint",
            "TestBox_V2.blueprint", "Tree_V2_NoSnapPoints.blueprint", "Tree_V2_SnapPoints.blueprint", "Watchtower_InfinityHammer.blueprint",
        };
        private static readonly ExportFormat[] Formats = { ExportFormat.BuildShare, ExportFormat.InfinityHammer };

        private string directory;
        [TestInitialize] public void Setup() => directory = Path.Combine(Path.GetTempPath(), "schemheim-export-test-" + Guid.NewGuid());
        [TestCleanup] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        private static BlueprintDocument Load(string file)
        {
            Assert.IsTrue(BlueprintLibrary.TryLoad(Path.Combine("resources", file), out var document, out var error), error);
            return document;
        }

        private static BlueprintDocument Parse(params string[] lines)
        {
            Assert.IsTrue(BlueprintDocument.TryParse("Source", lines, false, out var document, out var error), error);
            return document;
        }

        private static BlueprintDocument ReadBack(BlueprintExport.Result result, ExportFormat format, string name = "Exported")
        {
            Assert.IsTrue(BlueprintDocument.TryParse(name, result.Lines, format == ExportFormat.BuildShare, out var document, out var error),
                error + "\n" + string.Join("\n", result.Lines));
            return document;
        }

        private static void AssertSamePieces(BlueprintDocument expected, BlueprintDocument actual, ExportFormat format, string context)
        {
            Assert.AreEqual(expected.Pieces.Count, actual.Pieces.Count, context);
            for (int i = 0; i < expected.Pieces.Count; i++)
            {
                var a = expected.Pieces[i];
                var b = actual.Pieces[i];
                string where = $"{context} piece {i} ({a.name})";
                Assert.AreEqual(a.name, b.name, where);
                Assert.AreEqual(a.posX, b.posX, where);
                Assert.AreEqual(a.posY, b.posY, where);
                Assert.AreEqual(a.posZ, b.posZ, where);
                Assert.AreEqual(a.rotX, b.rotX, 1e-6f, where);
                Assert.AreEqual(a.rotY, b.rotY, 1e-6f, where);
                Assert.AreEqual(a.rotZ, b.rotZ, 1e-6f, where);
                Assert.AreEqual(a.rotW, b.rotW, 1e-6f, where);
                if (format == ExportFormat.BuildShare) continue;
                Assert.AreEqual(a.category, b.category, where);
                Assert.AreEqual(a.scaleX, b.scaleX, where);
                Assert.AreEqual(a.scaleY, b.scaleY, where);
                Assert.AreEqual(a.scaleZ, b.scaleZ, where);
                Assert.AreEqual(a.additionalInfo ?? "", b.additionalInfo ?? "", where);
            }
        }

        [TestMethod]
        public void EveryFixtureRoundTripsInBothFormats()
        {
            foreach (string file in Fixtures)
                foreach (var format in Formats)
                {
                    var source = Load(file);
                    var result = BlueprintExport.Serialize(source, format);
                    Assert.AreEqual(source.Pieces.Count, result.Exported, file);
                    var back = ReadBack(result, format, source.Name);
                    AssertSamePieces(source, back, format, $"{file} as {format}");
                    if (format == ExportFormat.BuildShare)
                    {
                        Assert.AreEqual(0, back.SnapPoints.Count, file);
                        continue;
                    }
                    Assert.AreEqual(source.Name, back.Name, file);
                    Assert.AreEqual(source.Creator, back.Creator, file);
                    Assert.AreEqual(source.Category, back.Category, file);
                    Assert.AreEqual(source.Description.Replace("\n", " "), back.Description, file);
                    CollectionAssert.AreEqual(source.SnapPoints.Select(p => p.Position).ToList(),
                        back.SnapPoints.Select(p => p.Position).ToList(), file);
                }
        }

        [TestMethod]
        public void WrittenFilesLoadThroughTheLibrary()
        {
            foreach (string file in Fixtures)
                foreach (var format in Formats)
                {
                    var source = Load(file);
                    var result = BlueprintExport.Serialize(source, format);
                    Assert.IsTrue(BlueprintExport.TryWrite(directory, source.Name, format, result.Lines, out var path, out var error), error);
                    Assert.AreEqual(BlueprintExport.Extension(format), Path.GetExtension(path));
                    Assert.IsTrue(BlueprintLibrary.TryLoad(path, out var back, out error), error);
                    AssertSamePieces(source, back, format, $"{file} as {format}");
                }
        }

        [TestMethod]
        public void InfinityHammerLayoutMatchesTheDocumentedFormat()
        {
            var tower = Load("Watchtower_InfinityHammer.blueprint");
            var lines = BlueprintExport.InfinityHammer(tower).Lines;
            CollectionAssert.AreEqual(new[]
            {
                "#Name:Watchtower", "#Creator:Infinity Hammer", "#Description:Lookout over the swamp edge", "#Category:InfinityHammer",
                "#Center:piece_bpcenterpoint", "#SnapPoints", "0;0;0", "#Pieces", "piece_bpcenterpoint;;0;0;0;0;0;0;1;;1;1;1;",
            }, lines.Take(9).ToArray());
            Assert.AreEqual("wood_pole_log_4;;-1;2;-1;0;0;0;1;;1;1;1;", lines[9]);
            Assert.AreEqual("sign;;0;5;1;0;0;0;1;Swamp ahead, bring poison resist;1;1;1;", lines.Single(l => l.StartsWith("sign;")));
        }

        [TestMethod]
        public void VBuildLayoutMatchesBuildShare()
        {
            var dock = Load("Dock_BuildShare.vbuild");
            var lines = BlueprintExport.VBuild(dock).Lines;
            Assert.AreEqual("wood_pole_log_4 0 0 0 1 -2 -1 0", lines[0]);
            Assert.IsTrue(lines.All(line => line.Split(' ').Length == 8), string.Join("\n", lines));
        }

        [TestMethod]
        public void NumbersUseInvariantCultureUnderGerman()
        {
            var previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                Assert.AreEqual("1,5", 1.5f.ToString(), "the test culture writes comma decimals");
                var source = Parse("#SnapPoints", "0.25;1.5;-2.75", "#Pieces", "wood_floor;Building;1.5;-2.25;1000.125;0;0;0;1;\"\";1.5;1;1");
                var vbuild = BlueprintExport.VBuild(source).Lines.Single();
                Assert.AreEqual("wood_floor 0 0 0 1 1.5 -2.25 1000.125", vbuild);
                var hammer = BlueprintExport.InfinityHammer(source).Lines;
                Assert.IsTrue(hammer.Contains("0.25;1.5;-2.75"), string.Join("\n", hammer));
                Assert.AreEqual("wood_floor;Building;1.5;-2.25;1000.125;0;0;0;1;;1.5;1;1;", hammer.Last());
                foreach (var format in Formats)
                    AssertSamePieces(source, ReadBack(BlueprintExport.Serialize(source, format), format), format, format.ToString());
            }
            finally { Thread.CurrentThread.CurrentCulture = previous; }
        }

        [TestMethod]
        public void ExportsNeverOverwriteAndAreNumbered()
        {
            var source = Load("Dock_BuildShare.vbuild");
            var lines = BlueprintExport.VBuild(source).Lines;
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "Dock.vbuild"), "keep me");
            Assert.IsTrue(BlueprintExport.TryWrite(directory, "Dock", ExportFormat.BuildShare, lines, out var second, out var error), error);
            Assert.AreEqual(Path.Combine(directory, "Dock 2.vbuild"), second);
            Assert.IsTrue(BlueprintExport.TryWrite(directory, "Dock", ExportFormat.BuildShare, lines, out var third, out error), error);
            Assert.AreEqual(Path.Combine(directory, "Dock 3.vbuild"), third);
            Assert.AreEqual("keep me", File.ReadAllText(Path.Combine(directory, "Dock.vbuild")));
            Assert.IsTrue(BlueprintExport.TryWrite(directory, "Dock", ExportFormat.InfinityHammer, lines, out var hammer, out error), error);
            Assert.AreEqual(Path.Combine(directory, "Dock.blueprint"), hammer, "each extension is numbered on its own");
            // No byte order mark: other mods read the first line as the first row.
            Assert.AreEqual((byte)'w', File.ReadAllBytes(second)[0]);
        }

        [TestMethod]
        public void StopsAfterTheCopyLimit()
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "Box.vbuild"), "");
            for (int number = 2; number <= BlueprintLibrary.MaxCopies; number++)
                File.WriteAllText(Path.Combine(directory, $"Box {number}.vbuild"), "");
            Assert.IsFalse(BlueprintExport.TryWrite(directory, "Box", ExportFormat.BuildShare, new[] { "x 0 0 0 1 0 0 0" }, out var path, out var error));
            Assert.IsNull(path);
            StringAssert.Contains(error, "already exist");
            Assert.AreEqual(BlueprintLibrary.MaxCopies, Directory.GetFiles(directory).Length);
        }

        [TestMethod]
        public void VBuildReportsWhatItDrops()
        {
            var cabin = Load("Cabin_Metadata.blueprint");
            var dropped = BlueprintExport.VBuild(cabin).Dropped;
            CollectionAssert.Contains(dropped.ToList(), "3 snap points");
            CollectionAssert.Contains(dropped.ToList(), "creator, description, category");
            CollectionAssert.Contains(dropped.ToList(), "the terrain section");
            Assert.IsTrue(dropped.Any(text => text.EndsWith("piece scale") || text.EndsWith("piece scales")), string.Join("; ", dropped));
            Assert.IsTrue(dropped.Any(text => text.Contains("piece text")), string.Join("; ", dropped));
            string status = BlueprintExport.Describe(BlueprintExport.VBuild(cabin), ExportFormat.BuildShare, "x.vbuild");
            StringAssert.Contains(status, "Not in this format: ");
            StringAssert.Contains(status, "3 snap points");
        }

        [TestMethod]
        public void InfinityHammerReportsOnlyWhatItDrops()
        {
            Assert.AreEqual(0, BlueprintExport.InfinityHammer(Load("Tree_V2_SnapPoints.blueprint")).Dropped.Count);
            var cabin = BlueprintExport.InfinityHammer(Load("Cabin_Metadata.blueprint")).Dropped;
            CollectionAssert.AreEquivalent(new[] { "line breaks in the description", "the terrain section" }, cabin.ToList());
            var plain = BlueprintExport.VBuild(Load("Dock_BuildShare.vbuild"));
            Assert.AreEqual(0, plain.Dropped.Count, string.Join("; ", plain.Dropped));
            Assert.IsFalse(BlueprintExport.Describe(plain, ExportFormat.BuildShare, "Dock.vbuild").Contains("Not in this format"));
        }

        [TestMethod]
        public void SpecialCharactersRoundTrip()
        {
            var source = Parse("#Name:Ragnhild's \"Hall\": 1/2 <ä>", "#Creator:Åsa; the bold", "#Category:Halls & Keeps",
                "#Description:\"Say \\\"hi\\\", then; go\"",
                "sign;Furniture;0;0;0;0;0;0;1;\"null\";1;1;1",
                "sign;Furniture;1;0;0;0;0;0;1;\"\\\"quoted\\\"\";1;1;1",
                "sign;Furniture;2;0;0;0;0;0;1;\"two\\nlines\";1;1;1",
                "sign;Furniture;3;0;0;0;0;0;1;\" padded \";1;1;1",
                "sign;Furniture;4;0;0;0;0;0;1;Plain, with {braces} and ünïcode;1;1;1",
                "sign;Furniture;5;0;0;0;0;0;1;null sign;1;1;1",
                "sign;Furniture;6;0;0;0;0;0;1;\"Odin\" watches you;1;1;1");
            var result = BlueprintExport.InfinityHammer(source);
            var back = ReadBack(result, ExportFormat.InfinityHammer);
            Assert.AreEqual(source.Name, back.Name);
            Assert.AreEqual(source.Creator, back.Creator);
            Assert.AreEqual(source.Category, back.Category);
            Assert.AreEqual(source.Description, back.Description);
            AssertSamePieces(source, back, ExportFormat.InfinityHammer, "special");
            Assert.AreEqual("two\nlines", back.Pieces[2].additionalInfo);

            Assert.IsTrue(BlueprintExport.TryWrite(directory, source.Name, ExportFormat.InfinityHammer, result.Lines, out var path, out var error), error);
            Assert.AreEqual("Ragnhild s Hall 1 2 ä.blueprint", Path.GetFileName(path));
            Assert.IsTrue(BlueprintLibrary.TryLoad(path, out var loaded, out error), error);
            Assert.AreEqual(source.Name, loaded.Name, "the #Name header keeps the full name");
        }

        [TestMethod]
        public void NamesTheFormatCannotHoldAreSkippedAndReported()
        {
            var source = Parse("wood_floor;Building;0;0;0;0;0;0;1;;1;1;1", "wood floor;Building;1;0;0;0;0;0;1;;1;1;1");
            var vbuild = BlueprintExport.VBuild(source);
            Assert.AreEqual(1, vbuild.Exported);
            CollectionAssert.Contains(vbuild.Dropped.ToList(), "1 piece with a name the format cannot hold");
            Assert.AreEqual(1, ReadBack(vbuild, ExportFormat.BuildShare).Pieces.Count);
            var hammer = BlueprintExport.InfinityHammer(source);
            Assert.AreEqual(2, hammer.Exported, "semicolon rows can hold a space");
            Assert.AreEqual("wood floor", ReadBack(hammer, ExportFormat.InfinityHammer).Pieces[1].name);
        }

        [TestMethod]
        public void FormatCycleVisitsBoth()
        {
            Assert.AreEqual(ExportFormat.InfinityHammer, BlueprintExport.Next(ExportFormat.BuildShare));
            Assert.AreEqual(ExportFormat.BuildShare, BlueprintExport.Next(ExportFormat.InfinityHammer));
            Assert.AreEqual(".vbuild", BlueprintExport.Extension(ExportFormat.BuildShare));
            Assert.AreEqual(".blueprint", BlueprintExport.Extension(ExportFormat.InfinityHammer));
        }
    }
}
