using System.Drawing;
using NUnit.Framework;

#pragma warning disable CS1591 // NUnit test names describe the behavior.

namespace WinMemoryCleaner.Test
{
    [TestFixture]
    public class TrayClickTests
    {
        [Test]
        public void CompletedPairIsConsumed()
        {
            var clicks = new TrayClickTracker();
            var size = new Size(4, 4);
            Assert.IsFalse(clicks.Register(100, Point.Empty, 500, size));
            Assert.IsTrue(clicks.Register(600, new Point(2, 1), 500, size));
            Assert.IsFalse(clicks.Register(650, Point.Empty, 500, size));
        }

        [Test]
        public void TimeoutMovementAndOtherButtonsBreakPairs()
        {
            var clicks = new TrayClickTracker();
            var size = new Size(4, 4);
            Assert.IsFalse(clicks.Register(100, Point.Empty, 500, size));
            Assert.IsFalse(clicks.Register(601, Point.Empty, 500, size));
            Assert.IsFalse(clicks.Register(701, new Point(4, 0), 500, size));
            clicks.Reset();
            Assert.IsFalse(clicks.Register(721, new Point(4, 0), 500, size));
        }

        [Test]
        public void TimestampWrapPreservesPair()
        {
            var clicks = new TrayClickTracker();
            var size = new Size(4, 4);
            Assert.IsFalse(clicks.Register(int.MaxValue - 20, Point.Empty, 500, size));
            Assert.IsTrue(clicks.Register(int.MinValue + 20, Point.Empty, 500, size));
        }
    }
}

#pragma warning restore CS1591
