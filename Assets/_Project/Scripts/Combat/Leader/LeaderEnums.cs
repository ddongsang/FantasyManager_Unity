namespace FantasyManager.Combat
{
    /// <summary>
    /// Leader-trait effect kinds assigned in v1 (deck-leader spec §3.1/§7). Names match LeaderTraitTable.EffectType
    /// exactly (parsed by name at assembly — LeaderTraitDef.Resolve). None = no effect / unparsed.
    /// </summary>
    public enum LeaderEffectType
    {
        None = 0,
        MeleeDamageUp,        // 1 선봉 맹세 — melee allies' given damage +P1
        OpeningRush,          // 2 기선 제압 — round time < P1 s: move ×(1+P2), given damage +P3
        SkillKillRefund,      // 3 연쇄 마법 — skill-damage kill: that slot's cooldown ×(1−P1)
        KillHeal,             // 4 전리품 사냥꾼 — the killer heals MaxHp × P1
        HealReceivedUp,       // 5 축복 — received skill heals ×(1+P1)
        LeaderAuraTakenDown,  // 6 깃발 아래로 — within P1 of the leader: taken damage −P2
        ExecuteDamageUp,      // 7 사냥 본능 — target HP < MaxHp × P1: given damage +P2
        GuardOath,            // 8 수호 맹세 — first drop below MaxHp × P1 this round: taken −P3 for P2 s
    }
}
