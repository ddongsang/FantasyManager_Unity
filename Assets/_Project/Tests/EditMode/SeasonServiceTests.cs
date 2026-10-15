using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Meta;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FantasyManager.Tests.EditMode
{
    /// <summary>
    /// rewards-season spec §4 / §15 — SeasonService: first-run init, SeasonId mismatch reset,
    /// corrupt negative RP, floor 0 + event only on change, Remaining/IsExpired with a fake
    /// clock, ctor never saves (ModifiedOnLoad reports it), debug reset, save round trip.
    /// </summary>
    public class SeasonServiceTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 10, 1, 9, 30, 0, DateTimeKind.Utc);

        private readonly List<string> _paths = new();

        [TearDown]
        public void TearDown()
        {
            foreach (string path in _paths)
            {
                if (File.Exists(path)) File.Delete(path);
            }
            _paths.Clear();
        }

        private CountingSaveService NewSave(Action<SaveData> prepare = null)
        {
            string path = MetaUiTestSupport.TempSavePath("season");
            _paths.Add(path);
            var save = new CountingSaveService(path);
            save.Load();
            prepare?.Invoke(save.Data);
            return save;
        }

        private static SeasonService Create(SaveService save, FakeClock clock, RewardTuning tuning = null) =>
            new SeasonService(new FakeGameData(), save, clock, tuning ?? new RewardTuning());

        // ── Initialization ───────────────────────────────────────────────

        [Test]
        public void NewSave_InitializesSeason1_StartingRp_StartPinnedToNow_WithoutSaving()
        {
            CountingSaveService save = NewSave();
            SeasonService season = Create(save, new FakeClock(T0));

            Assert.AreEqual(SeasonService.V1SeasonId, season.SeasonId);
            Assert.AreEqual(1000, season.RankPoint);
            Assert.AreEqual(T0, season.SeasonStartUtc);
            Assert.AreEqual(T0.AddDays(28), season.SeasonEndUtc);
            Assert.IsTrue(save.Data.Season.Initialized);
            Assert.IsTrue(season.ModifiedOnLoad);
            Assert.AreEqual(0, save.SaveCount, "ctor never saves (spec §4.2)");
        }

        [Test]
        public void PreSeasonSave_NullSection_IsCreatedAndInitialized()
        {
            CountingSaveService save = NewSave(d => d.Season = null);
            SeasonService season = Create(save, new FakeClock(T0));

            Assert.IsNotNull(save.Data.Season);
            Assert.AreEqual(1000, season.RankPoint);
        }

        [Test]
        public void ExistingSeason_IsRestored_StartNotRepinned()
        {
            long start = new DateTimeOffset(T0).ToUnixTimeSeconds();
            CountingSaveService save = NewSave(d => d.Season = new SeasonSaveData
            {
                Initialized = true, SeasonId = 1, RankPoint = 1234, SeasonStartUnixSeconds = start,
            });

            SeasonService season = Create(save, new FakeClock(T0.AddDays(3)));

            Assert.AreEqual(1234, season.RankPoint);
            Assert.AreEqual(T0, season.SeasonStartUtc);
            Assert.IsFalse(season.ModifiedOnLoad);
            Assert.AreEqual(0, save.SaveCount);
        }

        [Test]
        public void SeasonIdMismatch_ResetsToStartingValue()
        {
            CountingSaveService save = NewSave(d => d.Season = new SeasonSaveData
            {
                Initialized = true, SeasonId = 7, RankPoint = 50, SeasonStartUnixSeconds = 1000,
            });

            SeasonService season = Create(save, new FakeClock(T0), new RewardTuning(startingRankPoint: 900));

            Assert.AreEqual(SeasonService.V1SeasonId, season.SeasonId);
            Assert.AreEqual(900, season.RankPoint);
            Assert.AreEqual(T0, season.SeasonStartUtc);
            Assert.IsTrue(season.ModifiedOnLoad);
            Assert.AreEqual(0, save.SaveCount);
        }

        [Test]
        public void CorruptNegativeRp_IsFloored_WithWarning()
        {
            CountingSaveService save = NewSave(d => d.Season = new SeasonSaveData
            {
                Initialized = true, SeasonId = 1, RankPoint = -40, SeasonStartUnixSeconds = new DateTimeOffset(T0).ToUnixTimeSeconds(),
            });

            LogAssert.Expect(LogType.Warning, new Regex("RankPoint -40 is negative"));
            SeasonService season = Create(save, new FakeClock(T0));

            Assert.AreEqual(0, season.RankPoint);
            Assert.IsTrue(season.ModifiedOnLoad);
        }

        // ── ApplyDelta / event ───────────────────────────────────────────

        [Test]
        public void ApplyDelta_FloorZero_EventOnlyOnActualChange()
        {
            SeasonService season = Create(NewSave(), new FakeClock(T0));
            var fired = new List<int>();
            season.RankPointChanged += fired.Add;

            RankPointChange up = season.ApplyDelta(7);
            Assert.AreEqual(1000, up.Before);
            Assert.AreEqual(1007, up.After);
            Assert.AreEqual(7, up.AppliedDelta);
            CollectionAssert.AreEqual(new[] { 1007 }, fired, "one event per change");

            RankPointChange floor = season.ApplyDelta(-2000);
            Assert.AreEqual(0, floor.After);
            Assert.AreEqual(-2000, floor.RequestedDelta);
            Assert.AreEqual(-1007, floor.AppliedDelta);
            Assert.AreEqual(0, season.RankPoint);
            CollectionAssert.AreEqual(new[] { 1007, 0 }, fired);

            RankPointChange blocked = season.ApplyDelta(-5);
            Assert.AreEqual(0, blocked.Before);
            Assert.AreEqual(0, blocked.After);
            Assert.AreEqual(0, blocked.AppliedDelta);
            CollectionAssert.AreEqual(new[] { 1007, 0 }, fired, "no event when the floor blocks the change");

            season.ApplyDelta(0);
            Assert.AreEqual(2, fired.Count, "zero delta → no event");
        }

        [Test]
        public void ApplyDelta_NeverSaves()
        {
            CountingSaveService save = NewSave();
            SeasonService season = Create(save, new FakeClock(T0));
            season.ApplyDelta(12);
            season.ApplyDelta(-3);
            Assert.AreEqual(0, save.SaveCount);
            Assert.AreEqual(1009, save.Data.Season.RankPoint, "operates on the save section in memory");
        }

        [Test]
        public void DebugReset_RestoresStartingValue_EventOnChangeOnly()
        {
            SeasonService season = Create(NewSave(), new FakeClock(T0));
            int events = 0;
            season.RankPointChanged += _ => events++;

            season.ApplyDelta(-30);
            RankPointChange reset = season.DebugResetToStart();
            Assert.AreEqual(970, reset.Before);
            Assert.AreEqual(1000, reset.After);
            Assert.AreEqual(2, events);

            season.DebugResetToStart();
            Assert.AreEqual(2, events, "already at the starting value → no event");
        }

        // ── Remaining / expiry ───────────────────────────────────────────

        [Test]
        public void Remaining_And_IsExpired_FollowTheClock()
        {
            var clock = new FakeClock(T0);
            SeasonService season = Create(NewSave(), clock);

            Assert.AreEqual(TimeSpan.FromDays(28), season.Remaining);
            Assert.IsFalse(season.IsExpired);

            clock.Advance(TimeSpan.FromDays(27.5));
            Assert.AreEqual(TimeSpan.FromDays(0.5), season.Remaining);
            Assert.IsFalse(season.IsExpired);

            clock.Advance(TimeSpan.FromDays(1.5)); // T0 + 29d
            Assert.AreEqual(TimeSpan.Zero, season.Remaining);
            Assert.IsTrue(season.IsExpired);

            // v1: RP keeps accumulating after expiry (spec §4.3).
            season.ApplyDelta(5);
            Assert.AreEqual(1005, season.RankPoint);
        }

        [Test]
        public void ExpiredOnBoot_LogsInfoOnce_AndKeepsSeason()
        {
            CountingSaveService save = NewSave(d => d.Season = new SeasonSaveData
            {
                Initialized = true, SeasonId = 1, RankPoint = 1111, SeasonStartUnixSeconds = new DateTimeOffset(T0).ToUnixTimeSeconds(),
            });

            LogAssert.Expect(LogType.Log, new Regex("awaiting settlement"));
            SeasonService season = Create(save, new FakeClock(T0.AddDays(40)));

            Assert.IsTrue(season.IsExpired);
            Assert.AreEqual(1111, season.RankPoint, "no reset / rollover in v1");
        }

        [Test]
        public void SeasonLength_ComesFromTuning()
        {
            SeasonService season = Create(NewSave(), new FakeClock(T0), new RewardTuning(seasonLengthWeeks: 2));
            Assert.AreEqual(T0.AddDays(14), season.SeasonEndUtc);
        }

        // ── Persistence ──────────────────────────────────────────────────

        [Test]
        public void SaveRoundTrip_RestoresRpAndStart()
        {
            CountingSaveService save = NewSave();
            string path = _paths[_paths.Count - 1];
            SeasonService first = Create(save, new FakeClock(T0));
            first.ApplyDelta(42);
            save.Save();

            var reloaded = new SaveService(path);
            reloaded.Load();
            SeasonService second = new SeasonService(new FakeGameData(), reloaded, new FakeClock(T0.AddDays(10)), new RewardTuning());

            Assert.AreEqual(1042, second.RankPoint);
            Assert.AreEqual(T0, second.SeasonStartUtc, "start stays pinned across boots");
            Assert.AreEqual(TimeSpan.FromDays(18), second.Remaining);
            Assert.IsFalse(second.ModifiedOnLoad);
        }
    }
}
