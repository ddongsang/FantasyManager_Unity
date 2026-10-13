using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using FantasyManager.Data;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>acquisition spec §5.4/§5.5/§16 — SlotTimer states, remaining, skip cost, count normalization.</summary>
    public class SlotTimerTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 10, 12, 0, 0, 0, DateTimeKind.Utc);

        [Test]
        public void State_EmptyRunningReady_BoundaryIsReady()
        {
            var slot = new TimedSlotData();
            Assert.AreEqual(SlotState.Empty, SlotTimer.State(slot, T0));

            SlotTimer.Start(slot, T0, 100);
            Assert.AreEqual(SlotState.Running, SlotTimer.State(slot, T0));
            Assert.AreEqual(SlotState.Running, SlotTimer.State(slot, T0.AddSeconds(99)));
            Assert.AreEqual(SlotState.Ready, SlotTimer.State(slot, T0.AddSeconds(100))); // now == Finish
            Assert.AreEqual(SlotState.Ready, SlotTimer.State(slot, T0.AddSeconds(500)));
        }

        [Test]
        public void Remaining_IsNeverNegative()
        {
            var slot = new TimedSlotData();
            Assert.AreEqual(TimeSpan.Zero, SlotTimer.Remaining(slot, T0));

            SlotTimer.Start(slot, T0, 60);
            Assert.AreEqual(TimeSpan.FromSeconds(60), SlotTimer.Remaining(slot, T0));
            Assert.AreEqual(TimeSpan.FromSeconds(10), SlotTimer.Remaining(slot, T0.AddSeconds(50)));
            Assert.AreEqual(TimeSpan.Zero, SlotTimer.Remaining(slot, T0.AddSeconds(61)));
        }

        [Test]
        public void FinishNow_MakesRunningSlotReady_ClearEmptiesIt()
        {
            var slot = new TimedSlotData();
            SlotTimer.Start(slot, T0, 3600);

            SlotTimer.FinishNow(slot, T0.AddSeconds(5));
            Assert.AreEqual(SlotState.Ready, SlotTimer.State(slot, T0.AddSeconds(5)));

            SlotTimer.Clear(slot);
            Assert.AreEqual(SlotState.Empty, SlotTimer.State(slot, T0.AddSeconds(5)));
            Assert.IsFalse(slot.InUse);
        }

        [Test]
        public void SkipGemCost_CeilsHours()
        {
            Assert.AreEqual(0, SlotTimer.SkipGemCost(TimeSpan.Zero, 10));
            Assert.AreEqual(0, SlotTimer.SkipGemCost(TimeSpan.FromSeconds(-5), 10));
            Assert.AreEqual(10, SlotTimer.SkipGemCost(TimeSpan.FromMinutes(59), 10));
            Assert.AreEqual(10, SlotTimer.SkipGemCost(TimeSpan.FromHours(1), 10));
            Assert.AreEqual(20, SlotTimer.SkipGemCost(TimeSpan.FromHours(2), 10));
            Assert.AreEqual(30, SlotTimer.SkipGemCost(TimeSpan.FromHours(2) + TimeSpan.FromSeconds(1), 10));
            Assert.AreEqual(30, SlotTimer.SkipGemCost(new TimeSpan(2, 14, 30), 10)); // spec §5.5 example
        }

        private sealed class Slot
        {
            public bool InUse;
        }

        [Test]
        public void NormalizeCount_PadsWithEmpty()
        {
            var list = new List<Slot> { new Slot { InUse = true } };
            SlotTimer.NormalizeCount(list, 3, () => new Slot(), s => s.InUse, "test");

            Assert.AreEqual(3, list.Count);
            Assert.IsTrue(list[0].InUse);
            Assert.IsFalse(list[1].InUse);
            Assert.IsFalse(list[2].InUse);
        }

        [Test]
        public void NormalizeCount_TrimsOnlyEmptyExtras_KeepsInUseWithWarning()
        {
            var inUse = new Slot { InUse = true };
            var list = new List<Slot> { new Slot(), new Slot(), new Slot(), inUse, new Slot() };

            LogAssert.Expect(LogType.Warning, new Regex("slot 3 is in use"));
            SlotTimer.NormalizeCount(list, 2, () => new Slot(), s => s.InUse, "test");

            // index 4 (empty extra) trimmed; 3 (in use) kept; 2 (empty extra) trimmed.
            Assert.AreEqual(3, list.Count);
            Assert.AreSame(inUse, list[2]);
        }

        [Test]
        public void NormalizeCount_ReplacesNullEntries()
        {
            var list = new List<Slot> { null };
            SlotTimer.NormalizeCount(list, 1, () => new Slot(), s => s.InUse, "test");

            Assert.IsNotNull(list[0]);
        }
    }
}
