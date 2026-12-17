using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Blueprints;
using UnityEngine;

namespace PlanBuildTest
{
    // Sign text is written as a JSON string by SimpleJson and read back by JsonText. A character the two
    // disagree on made the text gain a pair of quotes on every save and load.
    [TestClass]
    public class SignTextRoundTripTests
    {
        private static string RoundTrip(string info) =>
            PieceEntry.FromBlueprint(new PieceEntry("sign", "Building", Vector3.zero, new Quaternion(0, 0, 0, 1), info, Vector3.one).line).additionalInfo;

        [TestMethod]
        public void EveryControlCharacterSurvivesSaveAndLoadTwice()
        {
            for (int c = 1; c < 0xa0; c++)
            {
                if (c >= ' ' && c < 0x7f) continue;
                string text = "a" + (char)c + "b";
                string once = RoundTrip(text);
                Assert.AreEqual(text, once, $"U+{c:X4} after one save");
                Assert.AreEqual(text, RoundTrip(once), $"U+{c:X4} after two saves");
            }
        }
    }
}
