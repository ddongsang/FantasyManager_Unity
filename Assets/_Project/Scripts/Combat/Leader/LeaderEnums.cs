namespace FantasyManager.Combat
{
    /// <summary>
    /// Leader-trait effect kinds (deck-leader spec §3.1/§7). Names match LeaderTraitTable.EffectType
    /// exactly (parsed by name at assembly — LeaderTraitDef.Resolve). None = no effect / unparsed.
    /// The comment number = the LeaderTraitTable id the effect is assigned to; SkillKillRefund is unassigned since
    /// 2026-11-25 (catalog-only, code kept — §7.4). New kinds are appended (values stay stable).
    /// </summary>
    public enum LeaderEffectType
    {
        None = 0,
        MeleeDamageUp,        // 1 선봉 맹세 — melee allies' given damage +P1
        OpeningRush,          // 2 기선 제압 — round time < P1 s: move ×(1+P2), given damage +P3
        SkillKillRefund,      // (unassigned, was 3 연쇄 마법) — skill-damage kill: that slot's cooldown ×(1−P1)
        KillHeal,             // 4 전리품 사냥꾼 — the killer heals MaxHp × P1
        HealReceivedUp,       // 5 축복 — received skill heals ×(1+P1)
        LeaderAuraTakenDown,  // 6 깃발 아래로 — within P1 of the leader: taken damage −P2
        ExecuteDamageUp,      // 7 사냥 본능 — target HP < MaxHp × P1: given damage +P2
        GuardOath,            // 8 수호 맹세 — first drop below MaxHp × P1 this round: taken −P3 for P2 s
        SkillCastRefund,      // 3 마력 순환 — ally skill cast: chance P1 → that slot's just-set cooldown ×(1−P2) (§7.4.1)
    }
}
