using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class MaterialExportTests
    {
        private string directory;
        [TestInitialize] public void Setup() => directory = Path.Combine(Path.GetTempPath(), "schemheim-export-test-" + Guid.NewGuid());
        [TestCleanup] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

        private static KeyValuePair<string, MaterialChecklist.Row> Row(string name, long need, long bag, long chests, bool marked) =>
            new KeyValuePair<string, MaterialChecklist.Row>(name, new MaterialChecklist.Row("$" + name, need, bag, chests, marked));

        [TestMethod]
        public void CsvListsEveryColumnWithGatherComputed()
        {
            string csv = MaterialExport.Csv(new[] { Row("Wood", 30, 10, 5, false), Row("Stone", 4, 9, 0, true) });
            Assert.AreEqual("Material,Need,Bag,Chests,Gather,Checked\nWood,30,10,5,15,no\nStone,4,9,0,0,yes\n", csv);
        }

        [TestMethod]
        public void CsvQuotesSeparatorsAndDefusesFormulas()
        {
            Assert.AreEqual("\"Iron, scrap\"", MaterialExport.Field("Iron, scrap"));
            Assert.AreEqual("\"Say \"\"hi\"\"\"", MaterialExport.Field("Say \"hi\""));
            Assert.AreEqual("'=1+1", MaterialExport.Field("=1+1"));
            Assert.AreEqual("'-Wood", MaterialExport.Field("-Wood"));
            Assert.AreEqual("", MaterialExport.Field(null));
            Assert.AreEqual("Træ", MaterialExport.Field("Træ"));
        }

        [TestMethod]
        public void EmptyListStillHasAHeader()
        {
            Assert.AreEqual(MaterialExport.Header + "\n", MaterialExport.Csv(new KeyValuePair<string, MaterialChecklist.Row>[0]));
        }

        [TestMethod]
        public void FileNamesAreSafeAndNameTheScope()
        {
            var time = new DateTime(2026, 12, 12, 9, 5, 7);
            Assert.AreEqual("Long house-materials-20261212-090507.csv", MaterialExport.FileName("Long house", false, time));
            Assert.AreEqual("a_b_c-layer-20261212-090507.csv", MaterialExport.FileName("a/b\\c", true, time));
            Assert.AreEqual("blueprint-materials-20261212-090507.csv", MaterialExport.FileName(" .. ", false, time));
            Assert.AreEqual("_up-materials-20261212-090507.csv", MaterialExport.FileName("..\\up", false, time));
            Assert.IsTrue(MaterialExport.FileName(new string('x', 300), false, time).Length < 120);
        }

        [TestMethod]
        public void WritingNeverOverwritesAnEarlierExport()
        {
            Assert.IsTrue(MaterialExport.TryWrite(directory, "house.csv", "first", out var first, out var error), error);
            Assert.IsTrue(MaterialExport.TryWrite(directory, "house.csv", "second", out var second, out error), error);
            Assert.AreEqual(Path.Combine(directory, "house.csv"), first);
            Assert.AreEqual(Path.Combine(directory, "house-2.csv"), second);
            Assert.AreEqual("first", File.ReadAllText(first));
            Assert.AreEqual("second", File.ReadAllText(second));
        }

        [TestMethod]
        public void ExportsStartWithAByteOrderMarkForSpreadsheets()
        {
            Assert.IsTrue(MaterialExport.TryWrite(directory, "house.csv", "Træ", out var path, out var error), error);
            var bytes = File.ReadAllBytes(path);
            CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBB, 0xBF }, new[] { bytes[0], bytes[1], bytes[2] });
            Assert.AreEqual("Træ", File.ReadAllText(path, Encoding.UTF8));
        }

        [TestMethod]
        public void UnwritableDirectoryReportsInsteadOfThrowing()
        {
            Directory.CreateDirectory(directory);
            string blocker = Path.Combine(directory, "file");
            File.WriteAllText(blocker, "");
            Assert.IsFalse(MaterialExport.TryWrite(Path.Combine(blocker, "sub"), "house.csv", "x", out var path, out var error));
            Assert.IsNull(path);
            StringAssert.Contains(error, "Cannot export materials");
        }

        [TestMethod]
        public void ExportsStopAfterNineHundredNinetyNineCopies()
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "a.csv"), "keep");
            for (int copy = 2; copy <= 999; copy++) File.WriteAllText(Path.Combine(directory, $"a-{copy}.csv"), "keep");
            Assert.IsFalse(MaterialExport.TryWrite(directory, "a.csv", "x", out var path, out var error));
            Assert.IsNull(path);
            StringAssert.Contains(error, "Too many exports");
            Assert.AreEqual(999, Directory.GetFiles(directory).Length);
        }

        [TestMethod]
        public void LayerCsvHasARowPerLayerAndMaterial()
        {
            var pieces = new[]
            {
                new ShoppingList.Piece("$ws", new[] { new KeyValuePair<string, int>("Wood", 4), new KeyValuePair<string, int>("Iron, scrap", 1) }, 2),
                new ShoppingList.Piece(null, new[] { new KeyValuePair<string, int>("Stone", 6) }, 1),
                new ShoppingList.Piece(null, new KeyValuePair<string, int>[0], 3),
            };
            var ranges = new Dictionary<int, string> { [1] = "-2.0–0.0 m", [2] = "0.0–2.0 m", [3] = "2.0–4.0 m" };
            string csv = MaterialExport.LayerCsv(ShoppingList.Layers(pieces, layer => ranges[layer], null));
            Assert.AreEqual(MaterialExport.LayerHeader + "\n" +
                "1,'-2.0–0.0 m,1,Stone,6\n" +
                "2,0.0–2.0 m,1,Wood,4\n" +
                "2,0.0–2.0 m,1,\"Iron, scrap\",1\n" +
                "3,2.0–4.0 m,1,,0\n", csv);
            Assert.AreEqual(MaterialExport.LayerHeader + "\n", MaterialExport.LayerCsv(null));
        }

        [TestMethod]
        public void LayerCsvFileNamesNameTheScope()
        {
            var time = new DateTime(2026, 12, 12, 9, 5, 7);
            Assert.AreEqual("Hall-by-layer-20261212-090507.csv", MaterialExport.FileName("Hall", false, time, byLayer: true));
            Assert.AreEqual("Hall-shown-by-layer-20261212-090507.csv", MaterialExport.FileName("Hall", true, time, byLayer: true));
        }
    }
}
