using FantasyManager.Data;

namespace FantasyManager.UI
{
    /// <summary>
    /// Korean wording for acquisition enums (acquisition spec §10.10). Meta returns
    /// enums only; every user-facing string lives here.
    ///
    /// Success values (<see cref="AcquisitionFailReason.None"/>,
    /// <see cref="ParentEligibility.Ok"/>) map to <c>null</c> = "nothing to show" —
    /// the collection pick mode relies on <c>Of(EvaluateParent(h)) == null</c> meaning
    /// "selectable" (spec §10.9). Every other value has non-empty text (guarded by
    /// AcquisitionTextTests).
    /// </summary>
    public static class AcquisitionText
    {
        public static string Of(AcquisitionFailReason reason) => reason switch
        {
            AcquisitionFailReason.None => null,
            AcquisitionFailReason.InvalidSlot => "잘못된 슬롯입니다",
            AcquisitionFailReason.SlotBusy => "이미 사용 중인 슬롯입니다",
            AcquisitionFailReason.SlotEmpty => "빈 슬롯입니다",
            AcquisitionFailReason.SlotNotReady => "아직 완료되지 않았습니다",
            AcquisitionFailReason.NoEmptySlot => "빈 슬롯이 없습니다",
            AcquisitionFailReason.InsufficientTicket => "티켓이 부족합니다",
            AcquisitionFailReason.InsufficientGold => "골드가 부족합니다",
            AcquisitionFailReason.InsufficientEssence => "에센스가 부족합니다",
            AcquisitionFailReason.InsufficientGem => "보석이 부족합니다",
            AcquisitionFailReason.InvalidBanner => "배너 정보가 올바르지 않습니다",
            AcquisitionFailReason.InvalidCount => "소환 횟수가 올바르지 않습니다",
            AcquisitionFailReason.InvalidTags => "태그 선택이 올바르지 않습니다",
            AcquisitionFailReason.InvalidParent => "부모 영웅을 찾을 수 없습니다",
            AcquisitionFailReason.SameParent => "같은 영웅을 두 부모로 고를 수 없습니다",
            AcquisitionFailReason.ParentOnCooldown => "쿨다운 중",
            AcquisitionFailReason.ParentGenerationLimit => "최종 세대",
            AcquisitionFailReason.DataError => "데이터 오류가 발생했습니다",
            _ => "알 수 없는 오류 (" + reason + ")",
        };

        public static string Of(ParentEligibility eligibility) => eligibility switch
        {
            ParentEligibility.Ok => null,
            ParentEligibility.GenerationLimit => "최종 세대",
            ParentEligibility.OnCooldown => "쿨다운 중",
            _ => "선택 불가 (" + eligibility + ")",
        };

        public static string Of(HeroGrade grade) => grade switch
        {
            HeroGrade.N => "N",
            HeroGrade.R => "R",
            HeroGrade.SR => "SR",
            HeroGrade.SSR => "SSR",
            _ => grade.ToString(),
        };
    }
}
