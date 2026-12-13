using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;
using UnityEngine;

namespace PlanBuildTest
{
    [TestClass]
    public class PositioningKeysTests
    {
        [TestMethod]
        public void DefaultHintsMatchTheOriginalText()
        {
            Assert.AreEqual("Ctrl + wheel: forward/back   |   Ctrl + X + wheel: sideways\n" +
                "Alt + wheel: height   |   Ctrl + Alt + wheel: rotate   |   Shift: larger steps",
                PositioningKeys.Default.Hints);
            Assert.AreEqual("Left click: corner A | Right click: corner B | Middle click: switch corner\n" +
                "Ctrl + wheel: forward/back | Ctrl + X + wheel: sideways | Alt + wheel: height | Shift: 1 m",
                PositioningKeys.Default.CaptureHints);
            Assert.IsTrue(PositioningKeys.Default.Valid);
        }

        [TestMethod]
        public void HintsNameCustomKeys()
        {
            var keys = new PositioningKeys(KeyCode.Mouse3, KeyCode.RightAlt, KeyCode.Z, KeyCode.CapsLock);
            Assert.AreEqual("Mouse3 + wheel: forward/back   |   Mouse3 + Z + wheel: sideways\n" +
                "Alt + wheel: height   |   Mouse3 + Alt + wheel: rotate   |   CapsLock: larger steps", keys.Hints);
        }

        [TestMethod]
        public void ModifiersAcceptTheirTwin()
        {
            var down = new HashSet<KeyCode> { KeyCode.RightControl };
            Assert.IsTrue(PositioningKeys.Held(KeyCode.LeftControl, down.Contains));
            Assert.IsFalse(PositioningKeys.Held(KeyCode.LeftAlt, down.Contains));
            down = new HashSet<KeyCode> { KeyCode.LeftShift };
            Assert.IsTrue(PositioningKeys.Held(KeyCode.RightShift, down.Contains));
        }

        [TestMethod]
        public void OrdinaryKeysHaveNoTwin()
        {
            var down = new HashSet<KeyCode> { KeyCode.X, KeyCode.None };
            Assert.IsTrue(PositioningKeys.Held(KeyCode.X, down.Contains));
            Assert.IsFalse(PositioningKeys.Held(KeyCode.Z, down.Contains));
            Assert.IsFalse(PositioningKeys.Held(KeyCode.None, down.Contains), "an unset key is never held");
            Assert.AreEqual(KeyCode.None, PositioningKeys.Twin(KeyCode.X));
        }

        [TestMethod]
        public void DuplicateOrUnsetKeysFallBackToDefaults()
        {
            var twins = new PositioningKeys(KeyCode.LeftControl, KeyCode.RightControl, KeyCode.X, KeyCode.LeftShift);
            Assert.IsFalse(twins.Valid, "left and right Ctrl count as one key");
            Assert.AreEqual(PositioningKeys.Default.Hints, twins.OrDefault().Hints);
            Assert.IsFalse(new PositioningKeys(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.None, KeyCode.LeftShift).Valid);
            Assert.IsFalse(new PositioningKeys(KeyCode.LeftControl, KeyCode.LeftAlt, KeyCode.LeftAlt, KeyCode.LeftShift).Valid);
            var custom = new PositioningKeys(KeyCode.Mouse3, KeyCode.LeftAlt, KeyCode.X, KeyCode.LeftShift);
            Assert.AreEqual(KeyCode.Mouse3, custom.OrDefault().Move);
        }
    }
}
