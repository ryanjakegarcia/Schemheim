using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class BlueprintDuplicateTests
    {
        private static string Line(string name, float x, float y, float z, float rx = 0, float ry = 0, float rz = 0, float rw = 1,
            string info = "\"\"", float scale = 1) =>
            string.Format(CultureInfo.InvariantCulture, "{0};Building;{1};{2};{3};{4};{5};{6};{7};{8};{9};{9};{9}",
                name, x, y, z, rx, ry, rz, rw, info, scale);

        private static ulong Print(params string[] lines) =>
            BlueprintDetails.FingerprintOf(lines.Select(PieceEntry.FromBlueprint));

        private static readonly string[] Hut =
        {
            Line("wood_floor", 0, 0, 0), Line("wood_floor", 2, 0, 0),
            Line("wood_wall", 0, 1, 1, 0, 0.7071068f, 0, 0.7071068f), Line("wood_roof", 1, 3, 0),
        };

        [TestMethod]
        public void TheSamePiecesInAnotherOrderAndPlaceMatch()
        {
            ulong hut = Print(Hut);
            Assert.AreNotEqual(0UL, hut);
            Assert.AreEqual(hut, Print(Hut.Reverse().ToArray()));
            var moved = new[]
            {
                Line("wood_roof", 101, 53, -40), Line("wood_floor", 102, 50, -40),
                Line("wood_wall", 100, 51, -39, 0, 0.7071068f, 0, 0.7071068f), Line("wood_floor", 100, 50, -40),
            };
            Assert.AreEqual(hut, Print(moved));
        }

        [TestMethod]
        public void TheOppositeQuaternionIsTheSameRotation()
        {
            var flipped = Hut.ToArray();
            flipped[2] = Line("wood_wall", 0, 1, 1, 0, -0.7071068f, 0, -0.7071068f);
            Assert.AreEqual(Print(Hut), Print(flipped));
        }

        [TestMethod]
        public void ScaleInfoAndTinyRoundingDoNotMatter()
        {
            var other = Hut.ToArray();
            other[0] = Line("wood_floor", 0.001f, 0, 0, info: "\"note\"", scale: 1.5f);
            Assert.AreEqual(Print(Hut), Print(other));
        }

        [TestMethod]
        public void AMovedTurnedRenamedOrMissingPieceDiffers()
        {
            ulong hut = Print(Hut);
            var moved = Hut.ToArray(); moved[1] = Line("wood_floor", 2, 0, 0.5f);
            var turned = Hut.ToArray(); turned[2] = Line("wood_wall", 0, 1, 1);
            var renamed = Hut.ToArray(); renamed[3] = Line("darkwood_roof", 1, 3, 0);
            Assert.AreNotEqual(hut, Print(moved));
            Assert.AreNotEqual(hut, Print(turned));
            Assert.AreNotEqual(hut, Print(renamed));
            Assert.AreNotEqual(hut, Print(Hut.Take(3).ToArray()));
            Assert.AreNotEqual(hut, Print(Hut.Concat(new[] { Hut[0] }).ToArray()));
        }

        [TestMethod]
        public void NoPiecesHasNoFingerprint()
        {
            Assert.AreEqual(0UL, Print());
            Assert.AreEqual(0UL, BlueprintDetails.FingerprintOf(null));
            Assert.AreEqual(0UL, Print(Line("wood_floor", float.NaN, 0, 0)));
        }

        // The index tags both copies, drops the tag when one changes, and the search finds them by tag.
        [TestMethod]
        public void TheIndexTagsEveryCopyAndForgetsAChangedOne()
        {
            string directory = Path.Combine(Path.GetTempPath(), "schemheim-duplicate-test-" + Guid.NewGuid());
            Directory.CreateDirectory(directory);
            try
            {
                string Write(string name, IEnumerable<string> lines)
                {
                    string path = Path.Combine(directory, name + ".blueprint");
                    File.WriteAllLines(path, lines);
                    return path;
                }
                string a = Write("hut", Hut);
                string b = Write("hut copy", Hut.Reverse());
                string c = Write("tower", new[] { Line("stone_wall_2x1", 0, 0, 0) });
                var files = new[] { a, b, c };
                var names = new[] { "hut", "hut copy", "tower" };
                var index = new BlueprintIndex(() => null, job => job());
                index.Sync(directory, files, names);
                for (int i = 0; i < 1000 && !index.Complete; i++) index.Work(null);
                index.Work(null);
                CollectionAssert.Contains(index.Tags(a).ToList(), BlueprintIndex.DuplicateTag);
                CollectionAssert.Contains(index.Tags(b).ToList(), BlueprintIndex.DuplicateTag);
                CollectionAssert.DoesNotContain(index.Tags(c).ToList(), BlueprintIndex.DuplicateTag);
                CollectionAssert.AreEqual(new[] { "hut", "hut copy" },
                    BlueprintFilter.Apply(names, name => name, name => index.Tags(files[Array.IndexOf(names, name)]), "tag:duplicate").ToArray());

                int revision = index.Get(a).Revision;
                File.WriteAllLines(b, Hut.Take(2));
                File.SetLastWriteTimeUtc(b, DateTime.UtcNow.AddMinutes(1));
                // A new file array makes the index check the files again.
                index.Sync(directory, files.ToArray(), names);
                for (int i = 0; i < 1000 && !index.Complete; i++) index.Work(null);
                index.Work(null);
                CollectionAssert.DoesNotContain(index.Tags(a).ToList(), BlueprintIndex.DuplicateTag);
                CollectionAssert.DoesNotContain(index.Tags(b).ToList(), BlueprintIndex.DuplicateTag);
                Assert.IsTrue(index.Get(a).Revision > revision, "the row of the copy left alone redraws");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
