using Microsoft.VisualStudio.TestTools.UnitTesting;
using UnityEngine;

namespace PlanBuild.Blueprints
{
    [TestClass]
    public class BlueprintParsing
    {
        [TestMethod]
        public void ParsePieceEntry_VBuild_1()
        {
            PieceEntry pieceEntry = PieceEntry.FromVBuild("wood_beam_45  -,55557  -,83147 -20,08298 1,177017 31,44012");
            Assert.AreEqual(pieceEntry.GetPosition(), new Vector3(-20.08298f, 1.177017f, 31.44012f));
        }

        [TestMethod]
        public void ParsePieceEntry_VBuild_2()
        {
            PieceEntry pieceEntry = PieceEntry.FromVBuild("wood_beam_45  -.55557  -.83147 -20.08298 1.177017 31.44012");

            Assert.AreEqual(pieceEntry.GetPosition(), new Vector3(-20.08298f, 1.177017f, 31.44012f));
        }

        [TestMethod]
        public void ParseBlueprint_V1()
        {
            Assert.IsTrue(PlanBuild.Client.BlueprintDocument.TryParse("TestBox_V1", System.IO.File.ReadLines("resources/TestBox_V1.blueprint"), false,
                out var document, out var error), error);
            Assert.AreEqual(6, document.Pieces.Count);
            Assert.AreEqual(0, document.SnapPoints.Count);
        }

        [TestMethod]
        public void AdditionalInfoKeepsTextThatIsNotAJsonString()
        {
            foreach (string info in new[] { "hello", "5", "true", "{\"a\":1}", "{}", "\"unterminated" })
            {
                var entry = PieceEntry.FromBlueprint($"sign;Furniture;0;0;0;0;0;0;1;{info}");
                Assert.AreEqual(info, entry.additionalInfo, info);
            }
            Assert.AreEqual("Welcome", PieceEntry.FromBlueprint("sign;Furniture;0;0;0;0;0;0;1;\"Welcome\"").additionalInfo);
            Assert.IsNull(PieceEntry.FromBlueprint("sign;Furniture;0;0;0;0;0;0;1;\"\"").additionalInfo);
        }

        // SimpleJson read only the first value: these lost their text or were cut short.
        [TestMethod]
        public void AdditionalInfoStartingLikeJsonIsKeptWhole()
        {
            foreach (string info in new[] { "nullify the gate", "null sign", "true love", "\"Odin\" watches you", "\"a\" b \"c\"", "\"bad \\q\"" })
            {
                Assert.AreEqual(info, PieceEntry.FromBlueprint($"sign;Furniture;0;0;0;0;0;0;1;{info}").additionalInfo, info);
            }
            Assert.IsNull(PieceEntry.FromBlueprint("sign;Furniture;0;0;0;0;0;0;1;null").additionalInfo);
            Assert.AreEqual("say \"hi\"\tthen é", PieceEntry.FromBlueprint("sign;Furniture;0;0;0;0;0;0;1;\"say \\\"hi\\\"\\tthen \\u00e9\"").additionalInfo);
        }

        [TestMethod]
        public void DescriptionStartingWithAQuoteIsKeptWhole()
        {
            Assert.AreEqual("\"Big\" hall \"v2\"", PlanBuild.Client.BlueprintDocument.DecodeDescription("\"Big\" hall \"v2\""));
            Assert.AreEqual("Big hall", PlanBuild.Client.BlueprintDocument.DecodeDescription("\"Big hall\""));
        }
    }
}
