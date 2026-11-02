using System;
using FantasyManager.Data;

namespace FantasyManager.UI
{
    /// <summary>Which parent(s) expressed the same allele as the child (inheritance tag, spec §10.8).</summary>
    public enum InheritSource
    {
        Pool,      // neither parent expressed it — it came out of the merged pool
        Parent1,
        Parent2,
        Both,
    }

    /// <summary>
    /// The two parent choices of a breeding popup, remembered for the BreedingScreen lifetime (spec §10.7,
    /// Q-A4-2): updated on every pick, cleared after a successful start. Plain class so it can be shared by the
    /// screen and every popup it opens, and unit-tested.
    /// </summary>
    public sealed class BreedingParentSelection
    {
        public string Parent1Id { get; private set; }
        public string Parent2Id { get; private set; }

        public string Get(int which) => which == 1 ? Parent1Id : Parent2Id;

        public void Set(int which, string heroId)
        {
            if (which == 1) Parent1Id = heroId;
            else Parent2Id = heroId;
        }

        public void Clear()
        {
            Parent1Id = null;
            Parent2Id = null;
        }

        /// <summary>
        /// On popup open: a remembered parent that no longer exists in the collection is dropped. An
        /// existing-but-ineligible parent is kept (the popup shows the reason and disables Start).
        /// </summary>
        public void DropMissing(IHeroCollection heroes)
        {
            if (heroes == null) return;
            if (!string.IsNullOrEmpty(Parent1Id) && heroes.Get(Parent1Id) == null) Parent1Id = null;
            if (!string.IsNullOrEmpty(Parent2Id) && heroes.Get(Parent2Id) == null) Parent2Id = null;
        }
    }

    /// <summary>
    /// Pure rules behind BreedingScreen / BreedingStartPopup / BreedingResultScreen (acquisition spec
    /// §10.7 / §10.8), static so they are unit-testable without a panel.
    /// </summary>
    public static class BreedingUiRules
    {
        public const string Unknown = "?";
        public const string NeedParentsText = "부모 2명을 선택하세요";

        /// <summary>Inheritance tag source: which parent snapshot(s) expressed the child's allele id.</summary>
        public static InheritSource SourceOf(int childAlleleId, int parent1AlleleId, int parent2AlleleId)
        {
            bool p1 = childAlleleId != 0 && childAlleleId == parent1AlleleId;
            bool p2 = childAlleleId != 0 && childAlleleId == parent2AlleleId;
            if (p1 && p2) return InheritSource.Both;
            if (p1) return InheritSource.Parent1;
            if (p2) return InheritSource.Parent2;
            return InheritSource.Pool;
        }

        /// <summary>
        /// Skill variant of <see cref="SourceOf"/> (skills §10): ids are compared by BASE skill id, because a mutated
        /// child skill (101 = enhanced 1) never equals the parent pool's original (1). Id 0 never matches.
        /// </summary>
        public static InheritSource SkillSourceOf(IGameDataProvider data, int childSkillId, int parent1SkillId, int parent2SkillId) =>
            SourceOf(HeroDetailSections.BaseSkillIdOf(data, childSkillId),
                HeroDetailSections.BaseSkillIdOf(data, parent1SkillId),
                HeroDetailSections.BaseSkillIdOf(data, parent2SkillId));

        /// <summary>True when the child's expressed skill is an enhanced (mutated) one.</summary>
        public static bool IsSkillMutation(IGameDataProvider data, int childSkillId) =>
            HeroDetailSections.IsEnhancedSkill(data, childSkillId);

        /// <summary>Mutation chip caption. TODO wording (skills §10).</summary>
        public const string MutationText = "돌연변이";

        /// <summary>Tag caption: "부모1" / "부모2" / "부모1·2" / "풀에서 발현".</summary>
        public static string SourceText(InheritSource source) => source switch
        {
            InheritSource.Parent1 => "부모1",
            InheritSource.Parent2 => "부모2",
            InheritSource.Both => "부모1·2",
            _ => "풀에서 발현",
        };

        /// <summary>
        /// Parent name for a running / ready card: the live hero's DisplayName, else its CharacterTable name; a
        /// hero that is gone falls back to the snapshot's character name (when one is known), else "?".
        /// </summary>
        public static string ParentName(HeroInfo hero, ParentSnapshot snapshot, IGameDataProvider data)
        {
            if (hero != null)
            {
                if (!string.IsNullOrEmpty(hero.DisplayName)) return hero.DisplayName;
                return CharacterName(data, hero.Genetic != null ? hero.Genetic.CharacterId : 0);
            }
            return snapshot != null && !snapshot.IsEmpty() ? CharacterName(data, snapshot.CharacterId) : Unknown;
        }

        /// <summary>CharacterTable display name, "?" when unknown.</summary>
        public static string CharacterName(IGameDataProvider data, int characterId)
        {
            CharacterData character = characterId == 0 ? null : data?.GetById<CharacterData>(characterId);
            return character != null && !string.IsNullOrEmpty(character.DisplayName) ? character.DisplayName : Unknown;
        }

        /// <summary>EssenceTypeTable display name for a key; the key itself when the row is missing.</summary>
        public static string EssenceName(IGameDataProvider data, string essenceKey)
        {
            EssenceTypeData row = string.IsNullOrEmpty(essenceKey) ? null : data?.GetByKey<EssenceTypeData>(essenceKey);
            return row != null && !string.IsNullOrEmpty(row.DisplayName) ? row.DisplayName : essenceKey ?? Unknown;
        }

        /// <summary>Two-line sub text of a running / ready card: "부모1 이름\n부모2 이름".</summary>
        public static string ParentsSubText(string parent1Name, string parent2Name) => parent1Name + "\n" + parent2Name;

        /// <summary>"Gold 1,000 · 혈통 에센스 3".</summary>
        public static string CostText(BreedingCostView cost, string essenceName) =>
            $"Gold {cost.Gold:N0} · {essenceName} {cost.EssenceAmount:N0}";

        /// <summary>
        /// Why "교배 시작" is disabled (null = startable). Order mirrors the service: slot → parents chosen →
        /// parents exist → each parent's eligibility → Gold → Essence. The service re-validates on click.
        /// </summary>
        public static string StartBlockText(IBreedingSlots breeding, IPlayerWallet wallet, IHeroCollection heroes,
            int slotIndex, string parent1Id, string parent2Id)
        {
            if (breeding == null) return AcquisitionText.Of(AcquisitionFailReason.DataError);
            if (slotIndex < 0 || slotIndex >= breeding.ConfiguredSlotCount) return AcquisitionText.Of(AcquisitionFailReason.InvalidSlot);
            if (string.IsNullOrEmpty(parent1Id) || string.IsNullOrEmpty(parent2Id)) return NeedParentsText;

            HeroInfo p1 = heroes?.Get(parent1Id);
            HeroInfo p2 = heroes?.Get(parent2Id);
            if (p1 == null || p2 == null) return AcquisitionText.Of(AcquisitionFailReason.InvalidParent);
            if (string.Equals(parent1Id, parent2Id, StringComparison.Ordinal)) return AcquisitionText.Of(AcquisitionFailReason.SameParent);

            string reason = AcquisitionText.Of(breeding.EvaluateParent(p1));
            if (reason != null) return "부모 1: " + reason;
            reason = AcquisitionText.Of(breeding.EvaluateParent(p2));
            if (reason != null) return "부모 2: " + reason;

            if (wallet != null)
            {
                BreedingCostView cost = breeding.GetCost();
                if (!wallet.CanAfford(CurrencyId.Gold, cost.Gold)) return AcquisitionText.Of(AcquisitionFailReason.InsufficientGold);
                if (!wallet.CanAfford(CurrencyId.Essence(cost.EssenceKey), cost.EssenceAmount))
                    return AcquisitionText.Of(AcquisitionFailReason.InsufficientEssence);
            }
            return null;
        }
    }
}
