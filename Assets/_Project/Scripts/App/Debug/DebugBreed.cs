#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using FantasyManager.Core;
using FantasyManager.Data;
using FantasyManager.Genetics;
using FantasyManager.Hero;
using UnityEngine;

namespace FantasyManager.App
{
    /// <summary>
    /// Dev-only breeding trigger (spec §8) — a stand-in for the real breeding
    /// UI/flow (8단계 UI, 9단계 orchestration). Editor-only: picks the first two
    /// distinct eligible heroes from the collection, breeds them via the pure
    /// <see cref="BreedingService.BreedChild"/>, then adds + saves the child.
    /// NOT orchestration — no resource spend, no cooldown start, no slot; just a
    /// Play Mode smoke harness. Attach to a GameObject and use the context menu.
    /// </summary>
    public sealed class DebugBreed : MonoBehaviour
    {
        // Seed a few gen-1 heroes when the save is empty, so "Breed First Two
        // Heroes" has parents. Mirrors DebugStarterTeam (Match asmdef, not
        // referenced here) using HeroFactory directly. Idempotent.
        [ContextMenu("Seed Starter Team (debug)")]
        private void SeedStarterTeam()
        {
            if (!GameServices.IsReady)
            {
                Log.Warn("DebugBreed: GameServices not ready.");
                return;
            }
            if (GameServices.Heroes.Count > 0)
            {
                Log.Info($"DebugBreed: collection already has {GameServices.Heroes.Count} heroes — skipping seed.");
                return;
            }

            string ownerId = GameServices.Save?.Data?.UserId ?? string.Empty;
            IReadOnlyList<CharacterData> characters = GameServices.Data.GetRows<CharacterData>();
            int grant = Math.Min(3, characters.Count);
            for (int i = 0; i < grant; i++)
            {
                HeroInfo hero = HeroFactory.CreateFirstGen(GameServices.Data, ownerId, characters[i].Id);
                if (hero != null) GameServices.Heroes.Add(hero);
            }
            (GameServices.Heroes as HeroCollection)?.Save();
            Log.Info($"DebugBreed: seeded {GameServices.Heroes.Count} starter heroes.");
        }

        [ContextMenu("Breed First Two Heroes")]
        private void BreedFirstTwoHeroes()
        {
            if (!GameServices.IsReady)
            {
                Log.Warn("DebugBreed: GameServices not ready.");
                return;
            }

            DateTime now = DateTime.UtcNow;
            IReadOnlyList<HeroInfo> all = GameServices.Heroes.GetAll();

            HeroInfo p1 = null;
            HeroInfo p2 = null;
            foreach (HeroInfo h in all)
            {
                if (!h.CanBecomeParent(now)) continue;
                if (p1 == null)
                {
                    p1 = h;
                    continue;
                }
                if (h.HeroId == p1.HeroId) continue; // distinct hero
                p2 = h;
                break;
            }

            if (p1 == null || p2 == null)
            {
                Log.Warn("DebugBreed: need at least two eligible heroes (CanBecomeParent). " +
                         "Run 'Seed Starter Team (debug)' first if the collection is empty.");
                return;
            }

            string ownerId = GameServices.Save?.Data?.UserId ?? string.Empty;
            int seed = Environment.TickCount; // 9단계 issues the real seed
            BreedResult result = BreedingService.BreedChild(GameServices.Data, p1, p2, ownerId, seed, now);

            if (!result.Success)
            {
                Log.Warn($"DebugBreed: breeding failed — {result.Reason}.");
                return;
            }

            GameServices.Heroes.Add(result.Child);
            // IHeroCollection has no Save(); persist via the concrete collection.
            (GameServices.Heroes as HeroCollection)?.Save();

            HeroInfo c = result.Child;
            Log.Info($"DebugBreed: bred child {c.HeroId} char={c.Genetic.CharacterId} gen={c.Genetic.Generation} " +
                     $"personality={c.Genetic.ExpressedPersonality} skill={c.Genetic.ExpressedBasicSkill} seed={seed}.");
        }
    }
}
#endif
