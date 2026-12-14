using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlanBuild.Client;

namespace PlanBuildTest
{
    [TestClass]
    public class TimeAgoTests
    {
        [TestMethod]
        public void RoundsDownToTheLargestSensibleUnit()
        {
            Assert.AreEqual("just now", TimeAgo.Describe(TimeSpan.FromSeconds(59)));
            Assert.AreEqual("1 min ago", TimeAgo.Describe(TimeSpan.FromSeconds(60)));
            Assert.AreEqual("59 min ago", TimeAgo.Describe(TimeSpan.FromMinutes(59.9)));
            Assert.AreEqual("1 h ago", TimeAgo.Describe(TimeSpan.FromHours(1)));
            Assert.AreEqual("47 h ago", TimeAgo.Describe(TimeSpan.FromHours(47.5)));
            Assert.AreEqual("2 days ago", TimeAgo.Describe(TimeSpan.FromHours(48)));
            Assert.AreEqual("30 days ago", TimeAgo.Describe(TimeSpan.FromDays(30.2)));
        }

        [TestMethod]
        public void ClockSkewIsJustNow()
        {
            Assert.AreEqual("just now", TimeAgo.Describe(TimeSpan.FromMinutes(-5)), "a file stamped in the future");
        }
    }
}
