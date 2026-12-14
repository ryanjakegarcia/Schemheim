using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class AutoBuildQueueTests
    {
        [TestMethod]
        public void TargetStaysVisibleUntilItsPacedAttempt()
        {
            var queue = new AutoBuildQueue();
            Assert.AreEqual(0, queue.Next(3, 0f, _ => true));
            Assert.AreEqual(0, queue.Next(3, 0.1f, _ => true));
            Assert.IsFalse(queue.TryAttempt(0.1f));
            Assert.IsTrue(queue.TryAttempt(0.5f));
            Assert.IsFalse(queue.TryAttempt(0.5f));
            Assert.AreEqual(1, queue.Next(3, 0.5f, _ => true));
            Assert.IsFalse(queue.TryAttempt(0.5f));
        }

        [TestMethod]
        public void PreferredPiecesComeFirst()
        {
            var queue = new AutoBuildQueue();
            // Pieces 0 and 1 would fall if built now; 2 would hold.
            bool Ready(int index) => index == 2;
            Assert.AreEqual(2, queue.Next(3, 0f, _ => true, Ready));
        }

        [TestMethod]
        public void WithoutPreferredPiecesAnyEligiblePieceIsChosen()
        {
            var queue = new AutoBuildQueue();
            Assert.AreEqual(1, queue.Next(3, 0f, index => index != 0, _ => false), "the estimate must never stall autobuild");
        }

        [TestMethod]
        public void AFallbackTargetGivesWayAfterItsAttempt()
        {
            var queue = new AutoBuildQueue();
            bool ready = false;
            int checks = 0;
            bool Eligible(int index) { checks++; return true; }
            Assert.AreEqual(0, queue.Next(3, 0f, Eligible, index => ready && index == 2));
            ready = true;
            checks = 0;
            Assert.AreEqual(0, queue.Next(3, 0.1f, Eligible, index => ready && index == 2), "kept until attempted");
            Assert.AreEqual(1, checks, "only the current target is rechecked between scans");
            Assert.IsTrue(queue.TryAttempt(0.5f));
            Assert.AreEqual(2, queue.Next(3, 0.5f, Eligible, index => ready && index == 2));
        }

        [TestMethod]
        public void LosingMaterialsSelectsAnotherPieceBeforeAttempting()
        {
            var queue = new AutoBuildQueue();
            int wood = 2;
            bool Eligible(int index) => index == 0 ? wood >= 2 : true;
            Assert.AreEqual(0, queue.Next(2, 0f, Eligible));
            wood = 0;
            Assert.AreEqual(1, queue.Next(2, 0.1f, Eligible));
            Assert.IsFalse(queue.TryAttempt(0.5f));
            Assert.IsTrue(queue.TryAttempt(0.6f));
        }

        [TestMethod]
        public void ChangingLayerDiscardsThePreviousTarget()
        {
            var queue = new AutoBuildQueue();
            var heights = new[] { 4f, 0f, 2f };
            var layers = new BlueprintLayers(heights);
            Assert.AreEqual(0, queue.Next(3, 0f, i => layers.Contains(heights[i])));
            layers.Bottom();
            Assert.AreEqual(1, queue.Next(3, 0.1f, i => layers.Contains(heights[i])));
            layers.Move(1);
            Assert.AreEqual(2, queue.Next(3, 0.2f, i => layers.Contains(heights[i])));
        }

        [TestMethod]
        public void FailedAttemptsAdvanceToOtherEligiblePieces()
        {
            var queue = new AutoBuildQueue();
            Assert.AreEqual(1, queue.Next(3, 0f, i => i != 0));
            Assert.IsTrue(queue.TryAttempt(0.5f));
            Assert.AreEqual(2, queue.Next(3, 0.5f, i => i != 0));
            Assert.IsTrue(queue.TryAttempt(1f));
            Assert.AreEqual(1, queue.Next(3, 1f, i => i != 0));
        }

        [TestMethod]
        public void NoEligiblePiecesClearsSelectionAndCannotAttempt()
        {
            var queue = new AutoBuildQueue();
            Assert.AreEqual(0, queue.Next(2, 0f, _ => true));
            Assert.IsNull(queue.Next(2, 0.1f, _ => false));
            Assert.IsFalse(queue.TryAttempt(1f));
            Assert.IsNull(queue.Next(0, 1f, _ => { Assert.Fail("Empty blueprint"); return false; }));
        }

        [TestMethod]
        public void ResetDiscardsTimingAndCandidateState()
        {
            var queue = new AutoBuildQueue();
            Assert.AreEqual(0, queue.Next(3, 100f, _ => true));
            queue.Reset();
            Assert.IsFalse(queue.TryAttempt(101f));
            Assert.AreEqual(0, queue.Next(1, 0f, _ => true));
            Assert.IsTrue(queue.TryAttempt(0.5f));
        }

        [TestMethod]
        public void APreferredPieceThatIsNotEligibleIsSkipped()
        {
            var queue = new AutoBuildQueue();
            // 1 would hold but lacks materials; 3 would hold and can be built.
            Assert.AreEqual(3, queue.Next(4, 0f, index => index != 1, index => index == 1 || index == 3));
        }

        [TestMethod]
        public void AnEmptyScanWaitsBeforeScanningAgain()
        {
            var queue = new AutoBuildQueue();
            bool open = false;
            Assert.IsNull(queue.Next(3, 0f, _ => open));
            open = true;
            Assert.IsNull(queue.Next(3, 0.2f, _ => open), "rescanning every frame would test every piece");
            Assert.AreEqual(0, queue.Next(3, 0.5f, _ => open));
        }
    }
}
