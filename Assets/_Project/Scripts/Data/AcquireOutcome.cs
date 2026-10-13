namespace FantasyManager.Data
{
    /// <summary>
    /// Result of a single-hero acquisition (recruit Claim / SkipAndClaim; breeding
    /// reuses it in A4). On failure <see cref="Hero"/> is default and Reason says why.
    /// </summary>
    public readonly struct AcquireOutcome
    {
        public readonly bool Success;
        public readonly AcquisitionFailReason Reason;   // None on success
        public readonly AcquiredHero Hero;              // valid only when Success

        public AcquireOutcome(bool success, AcquisitionFailReason reason, AcquiredHero hero)
        {
            Success = success;
            Reason = reason;
            Hero = hero;
        }

        public static AcquireOutcome Fail(AcquisitionFailReason reason) =>
            new AcquireOutcome(false, reason, default);

        public static AcquireOutcome Ok(AcquiredHero hero) =>
            new AcquireOutcome(true, AcquisitionFailReason.None, hero);
    }
}
