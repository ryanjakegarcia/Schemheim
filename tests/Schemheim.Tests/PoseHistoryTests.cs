using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;
using Pose = PlanBuild.Client.PoseHistory.Pose;

namespace PlanBuildTest
{
    [TestClass]
    public class PoseHistoryTests
    {
        private static Pose At(float x, float yaw = 0) => new Pose(new Vector3(x, 0, 0), yaw);

        [TestMethod]
        public void NothingToUndoUntilTheHologramMoves()
        {
            var history = new PoseHistory();
            Assert.IsFalse(history.CanUndo);
            history.Observe(At(0), 0);
            history.Observe(At(0), 5);
            Assert.IsFalse(history.CanUndo, "the first pose and repeats are not moves");
        }

        [TestMethod]
        public void QuickStepsUndoAsOneMove()
        {
            var history = new PoseHistory();
            history.Observe(At(0), 0);
            for (int step = 1; step <= 10; step++) history.Observe(At(step * 0.1f), 10 + step * 0.2f);
            Assert.AreEqual(1, history.Count);
            Assert.AreEqual(0f, history.Undo().Position.x);
            Assert.IsFalse(history.CanUndo);
        }

        [TestMethod]
        public void PausedMovesUndoOneAtATime()
        {
            var history = new PoseHistory();
            history.Observe(At(0), 0);
            history.Observe(At(1), 10);
            history.Observe(At(2), 20);
            history.Observe(At(2, 90), 30);
            Assert.AreEqual(3, history.Count);
            Assert.AreEqual(0f, history.Undo().Yaw, "the turn comes back first");
            Assert.AreEqual(1f, history.Undo().Position.x);
            Assert.AreEqual(0f, history.Undo().Position.x);
        }

        [TestMethod]
        public void UndoneMoveIsNotRecordedAsANewOne()
        {
            var history = new PoseHistory();
            history.Observe(At(0), 0);
            history.Observe(At(5), 10);
            var back = history.Undo();
            history.Observe(back, 10.2f);
            Assert.IsFalse(history.CanUndo);
            history.Observe(At(3), 10.4f);
            Assert.AreEqual(1, history.Count, "a move right after undo still counts, even inside the settle time");
            Assert.AreEqual(0f, history.Undo().Position.x);
        }

        [TestMethod]
        public void KeepsOnlyTheLatestMoves()
        {
            var history = new PoseHistory();
            history.Observe(At(0), 0);
            for (int i = 1; i <= PoseHistory.Max + 5; i++) history.Observe(At(i), i * 10);
            Assert.AreEqual(PoseHistory.Max, history.Count);
            float last = 0;
            while (history.CanUndo) last = history.Undo().Position.x;
            Assert.AreEqual(5f, last, "the oldest five fell off");
        }

        [TestMethod]
        public void ResetForgetsEverything()
        {
            var history = new PoseHistory();
            history.Observe(At(0), 0);
            history.Observe(At(1), 10);
            history.Reset();
            Assert.IsFalse(history.CanUndo);
            history.Observe(At(7), 11);
            Assert.IsFalse(history.CanUndo, "the first pose after a reset is the new start");
        }

        [TestMethod]
        public void ABreakKeepsQuickClicksApart()
        {
            var history = new PoseHistory();
            history.Observe(At(0), 0);
            history.Break();
            history.Observe(At(1), 0.1f);
            history.Break();
            history.Observe(At(2), 0.2f);
            Assert.AreEqual(2, history.Count);
            Assert.AreEqual(1f, history.Undo().Position.x);
        }

        [TestMethod]
        public void UndoNeedsAnEarlierPose()
        {
            Assert.ThrowsException<System.ArgumentOutOfRangeException>(() => new PoseHistory().Undo(), "callers check CanUndo first");
        }

        [TestMethod]
        public void RoundingNoiseInYawIsNotAMove()
        {
            var history = new PoseHistory();
            history.Observe(At(0, 90f), 0);
            history.Observe(At(0, 90.000001f), 10);
            Assert.IsFalse(history.CanUndo);
        }
    }
}
