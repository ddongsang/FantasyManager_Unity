using System.Collections.Generic;
using FantasyManager.Data;
using NUnit.Framework;
using UnityEngine;

namespace FantasyManager.Tests.EditMode
{
    public class JsonWrapperRoundTripTests
    {
        [Test]
        public void Json_Wrapper_RoundTrip()
        {
            var original = new ConstantTable
            {
                rows = new List<ConstantData>
                {
                    new ConstantData { Key = "A", IntValue = 1, FloatValue = 1.5f, StringValue = "x" },
                    new ConstantData { Key = "B", IntValue = 2, FloatValue = 2.5f, StringValue = "y" },
                }
            };

            string json = JsonUtility.ToJson(original, prettyPrint: true);
            var roundTripped = JsonUtility.FromJson<ConstantTable>(json);

            Assert.IsNotNull(roundTripped);
            Assert.IsNotNull(roundTripped.rows);
            Assert.AreEqual(2, roundTripped.rows.Count);
            Assert.AreEqual("A", roundTripped.rows[0].Key);
            Assert.AreEqual(1, roundTripped.rows[0].IntValue);
            Assert.AreEqual(1.5f, roundTripped.rows[0].FloatValue);
            Assert.AreEqual("y", roundTripped.rows[1].StringValue);
        }
    }
}
