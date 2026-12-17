using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class HammerToolTests
    {
        [TestMethod]
        public void AUsableHammerInHandLeavesTheStatusToAssistance()
        {
            Assert.IsNull(HammerTool.Note(holdingHammer: true, heldWorn: false, wornHammerInInventory: false));
        }

        [TestMethod]
        public void AWornHammerInHandSaysToRepairIt()
        {
            Assert.AreEqual(HammerTool.WornInHand, HammerTool.Note(true, true, false));
        }

        // Filmed in game: the hammer wore out mid-build, Valheim put it away, and the status kept
        // saying "Autobuilding Thatch Roof 26°" for half an hour with nothing being placed.
        [TestMethod]
        public void AHammerThatWoreOutAndWasPutAwayIsNamedNotTheLastPiece()
        {
            Assert.AreEqual(HammerTool.WornPutAway, HammerTool.Note(false, false, true));
        }

        [TestMethod]
        public void NoHammerInHandAsksForOne()
        {
            Assert.AreEqual(HammerTool.Equip, HammerTool.Note(false, false, false));
        }
    }
}
