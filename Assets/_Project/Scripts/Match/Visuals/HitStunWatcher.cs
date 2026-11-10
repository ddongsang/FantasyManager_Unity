namespace FantasyManager.Match
{
    /// <summary>
    /// combat-baseline §12.2 — tracks the last seen <c>HeroCombatant.HitStunSerial</c> for one view. The view polls
    /// the serial every frame; <see cref="Poll"/> is true exactly once per change (several restarts within one
    /// frame — fast match speed — collapse into one motion request). <see cref="Reset"/> at bind time so the first
    /// frame never fires for a stun that happened before the view existed. Pure value type, no allocation —
    /// EditMode-testable without a player loop.
    /// </summary>
    internal struct HitStunWatcher
    {
        private int _lastSerial;

        public void Reset(int currentSerial) => _lastSerial = currentSerial;

        public bool Poll(int currentSerial)
        {
            if (currentSerial == _lastSerial) return false;
            _lastSerial = currentSerial;
            return true;
        }
    }
}
