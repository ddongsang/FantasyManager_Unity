using System.Text.RegularExpressions;
using FantasyManager.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// combat-ai spec §14 A — string -> enum parsing (assembly-time, I3).
    /// </summary>
    public class AiEnumsTests
    {
        [Test]
        public void ParseEnum_ExactAndCaseInsensitive()
        {
            Assert.AreEqual(PositionBehavior.Retreat, AiEnums.ParseEnum("Retreat", PositionBehavior.HoldLine));
            Assert.AreEqual(ReactionPattern.Avenger, AiEnums.ParseEnum("avenger", ReactionPattern.Independent));
            Assert.AreEqual(OpTactic.LastStand, AiEnums.ParseEnum("LASTSTAND", OpTactic.FocusFire));
            Assert.AreEqual(MoveTactic.Phalanx, AiEnums.ParseEnum("phalanx", MoveTactic.ForcedMarch));
        }

        [Test]
        public void ParseEnum_NullOrEmpty_ReturnsFallbackQuietly()
        {
            Assert.AreEqual(TargetPriority.Nearest, AiEnums.ParseEnum(null, TargetPriority.Nearest));
            Assert.AreEqual(TargetPriority.Nearest, AiEnums.ParseEnum("", TargetPriority.Nearest));
        }

        [Test]
        public void ParseEnum_None_ParsesToNoneValue()
        {
            // "None" is a real member of these enums, so it parses (not a typo).
            Assert.AreEqual(ReactionPattern.None, AiEnums.ParseEnum("None", ReactionPattern.Independent));
        }

        [Test]
        public void ParseEnum_UnknownString_WarnsAndFallsBack()
        {
            LogAssert.Expect(LogType.Warning, new Regex("unknown"));
            Assert.AreEqual(PositionBehavior.HoldLine, AiEnums.ParseEnum("Teleport", PositionBehavior.HoldLine));
        }
    }
}
