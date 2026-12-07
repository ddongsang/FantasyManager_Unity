using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    /// <summary>
    /// One enemy deck snapshot (map-terrain spec §2.4, M6 ✅QC) — <c>EnemyDeckTable.json</c>, written by the editor
    /// exporter (no CSV — the same exception as MapTable, ADR 2026-11-27). Replaces the retired flat 5-slot
    /// EnemyPresetData. Engine-agnostic POCO; HeroInfo / DeckPresetData are the save's own shapes (JsonUtility).
    /// Positions are stored on the PLAYER side (left, as the deck's author saw them); assembly flips X (§10.2).
    /// Hero ids are <c>E{Id}_{k}</c> (k = lineup order) and <see cref="DeckPresetData.LeaderHeroId"/> uses the same ids.
    /// </summary>
    [Serializable]
    public class EnemyDeckData : IIntKeyedRow
    {
        int IIntKeyedRow.RowKey => Id;   // pick sort key (MatchAssembler.PickEnemyDeck)

        public int Id;                   // 1~
        public string Name;              // personality label (debug/log only, never on screen)
        public List<HeroInfo> Heroes = new();   // 1~5, save format (genetics, pools, leader trait, name, level)
        public DeckPresetData Deck = new();     // lineup (HeroId → Heroes) + MoveTactic/OpTactic/LeaderHeroId
    }

    [Serializable]
    public class EnemyDeckTable
    {
        public List<EnemyDeckData> rows;
    }
}
