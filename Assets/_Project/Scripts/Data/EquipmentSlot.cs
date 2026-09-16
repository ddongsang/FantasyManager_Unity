using System;
using System.Collections.Generic;

namespace FantasyManager.Data
{
    // Inlined next to its sole owner (CLAUDE.md enum-file rule: inline a small
    // enum tightly coupled to one type; a domain enum file is for a "few"
    // enums, which Data doesn't have yet — hero-data-model spec §2.5/Q4).
    public enum EquipmentSlotType
    {
        Weapon,
        Armor,
        Accessory
    }

    /// <summary>
    /// One equipment slot on a hero (hero-data-model spec §2.5). v1: slot
    /// structure only — equip effects/application are a later step.
    /// </summary>
    [Serializable]
    public struct EquipmentSlot
    {
        public EquipmentSlotType SlotType;
        public int EquipmentId; // EquipmentTable id, 0 = empty slot
        public List<int> GrantedSkillIds; // SkillTable ids

        public bool IsEmpty() => EquipmentId == 0;
    }
}
