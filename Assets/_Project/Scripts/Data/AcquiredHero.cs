namespace FantasyManager.Data
{
    /// <summary>
    /// One acquired hero in an operation result (acquisition spec §5.6). IsNew =
    /// no hero of the same CharacterId before the operation AND first occurrence
    /// within the operation.
    /// </summary>
    public readonly struct AcquiredHero
    {
        public readonly string HeroId;
        public readonly int CharacterId;
        public readonly HeroGrade Grade;
        public readonly bool IsNew;

        public AcquiredHero(string heroId, int characterId, HeroGrade grade, bool isNew)
        {
            HeroId = heroId;
            CharacterId = characterId;
            Grade = grade;
            IsNew = isNew;
        }
    }
}
