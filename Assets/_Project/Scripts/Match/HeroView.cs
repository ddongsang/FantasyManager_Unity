using FantasyManager.Combat;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Placeholder visual bound to one HeroCombatant (match-flow spec §7).
    /// Reads Position/CurrentHp from the shared combatant reference every
    /// LateUpdate (continuous state, spec §6.0) — discrete combat moments
    /// (hit/death) instead arrive via MatchViewObserver's ISimObserver calls
    /// (ShowHit/PlayDeath), never polled. Real mesh/animation is an art-stage
    /// concern (spec §0) — this script only drives a capsule placeholder
    /// authored by a human in the prefab.
    /// </summary>
    public class HeroView : MonoBehaviour
    {
        [SerializeField] private GameObject _visualRoot; // placeholder capsule root, hidden on death
        [SerializeField] private Renderer _bodyRenderer; // tinted by team color, flashed on hit
        [SerializeField] private float _hpBarHeightOffset = 2f;
        [SerializeField] private Color _hitFlashColor = Color.white;
        [SerializeField] private float _hitFlashSeconds = 0.12f;

        private HeroCombatant _combatant;
        private HpBarView _hpBar;
        private float _simToWorldScale = 0.01f;
        private float _turnSpeedDegPerSec = 360f;

        private MaterialPropertyBlock _propertyBlock;
        private Color _baseColor = Color.white;
        private float _hitFlashRemaining;
        private SimVec2 _facingFrom;
        private bool _isDead;

        // Spawn-time bind (match-flow spec §7.3) — called once by MatchLauncher
        // right after Instantiate. simToWorldScale/turnSpeedDegPerSec are read
        // once from MatchController/ConstantTable by the caller so every view
        // shares one tuning source.
        public void Bind(HeroCombatant combatant, HpBarView hpBar, float simToWorldScale, float turnSpeedDegPerSec)
        {
            _combatant = combatant;
            _hpBar = hpBar;
            _simToWorldScale = simToWorldScale;
            _turnSpeedDegPerSec = turnSpeedDegPerSec;
            _facingFrom = combatant.Position;
            _isDead = false;
            _hitFlashRemaining = 0f;

            if (_visualRoot != null) _visualRoot.SetActive(true);
            if (_hpBar != null) _hpBar.gameObject.SetActive(true);

            transform.position = SimWorld.ToWorld(combatant.Position, _simToWorldScale);
        }

        // Team-color tint for the placeholder capsule (spec §0/§7 "캡슐 + 팀/클래스 색").
        public void SetBodyColor(Color color)
        {
            _baseColor = color;
            ApplyColor(color);
        }

        private void LateUpdate()
        {
            if (_combatant == null || _isDead) return;

            SimVec2 pos = _combatant.Position;
            Vector3 worldPos = SimWorld.ToWorld(pos, _simToWorldScale);
            transform.position = worldPos;

            SimVec2 delta = pos - _facingFrom;
            if (delta.SqrMagnitude() > 1e-6f)
            {
                Vector3 worldDir = SimWorld.ToWorld(delta, 1f); // direction only — scale-independent
                worldDir.y = 0f;
                if (worldDir.sqrMagnitude > 1e-6f)
                {
                    Quaternion targetRot = Quaternion.LookRotation(worldDir, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot,
                        _turnSpeedDegPerSec * Time.deltaTime);
                }
            }
            _facingFrom = pos; // stationary this frame -> facing simply holds (spec §7.2)

            if (_hpBar != null)
            {
                float ratio = _combatant.Stats.MaxHp > 0f ? _combatant.CurrentHp / _combatant.Stats.MaxHp : 0f;
                _hpBar.SetFill(ratio);
                _hpBar.transform.position = worldPos + Vector3.up * _hpBarHeightOffset;
            }

            if (_hitFlashRemaining > 0f)
            {
                _hitFlashRemaining -= Time.deltaTime;
                if (_hitFlashRemaining <= 0f) ApplyColor(_baseColor);
            }
        }

        // ISimObserver-driven discrete moment (spec §6.1/§14.2) — fires on
        // EVERY attack, hit/crit/evade alike.
        public void ShowHit(in AttackResult result)
        {
            if (result.Evaded)
            {
                // v1 placeholder: no dedicated "miss" visual yet.
                // TODO: damage-number / miss-text popup — UI/art stage.
                return;
            }

            _hitFlashRemaining = _hitFlashSeconds;
            ApplyColor(_hitFlashColor);
            // TODO: damage-number popup (result.Damage / result.Critical) — UI/art stage.
        }

        public void ShowAttackPose()
        {
            // Placeholder no-op — real attack animation is an art-stage concern (spec §0).
        }

        // Idempotent (spec §7.2) — safe to call more than once (e.g. it is
        // already hidden going into a new round; no revival in v1).
        public void PlayDeath()
        {
            _isDead = true;
            if (_visualRoot != null) _visualRoot.SetActive(false);
            if (_hpBar != null) _hpBar.gameObject.SetActive(false);
        }

        private void ApplyColor(Color color)
        {
            if (_bodyRenderer == null) return;

            _propertyBlock ??= new MaterialPropertyBlock();
            _bodyRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor("_BaseColor", color); // URP Lit/Unlit base color property
            _bodyRenderer.SetPropertyBlock(_propertyBlock);
        }
    }
}
