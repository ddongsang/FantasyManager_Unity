using UnityEngine;
using UnityEngine.UI;

namespace FantasyManager.Match
{
    /// <summary>
    /// World-space uGUI HP bar (ADR 2026-09-10, match-flow spec §8). Pure
    /// push target — HeroView calls SetFill every LateUpdate (continuous-
    /// state push, not polling and not an event subscription), so there is
    /// no bind/unbind lifecycle to manage here (CLAUDE.md event-lifecycle
    /// rule doesn't apply).
    /// </summary>
    public class HpBarView : MonoBehaviour
    {
        [SerializeField] private Image _fill; // fillMethod=Horizontal, authored in the prefab
        [SerializeField] private Image _teamTint; // background tint (Team0=blue/Team1=red)
        [SerializeField] private Image _classTint; // accent tint (HeroClassData.ClassColorHex)
        [SerializeField] private Camera _billboardCamera; // defaults to Camera.main if unset

        private void Awake()
        {
            if (_billboardCamera == null) _billboardCamera = Camera.main;
        }

        public void SetFill(float ratio01)
        {
            if (_fill == null) return;
            _fill.fillAmount = Mathf.Clamp01(ratio01);
        }

        public void SetTeamColor(Color color)
        {
            if (_teamTint != null) _teamTint.color = color;
        }

        public void SetClassColor(Color color)
        {
            if (_classTint != null) _classTint.color = color;
        }

        /// <summary>
        /// World position of the bar's TOP edge centre (canvas rect pivot + height x lossy scale). The formation screen
        /// projects it to place the TacticEdit name label just above the bar in screen pixels (team-tactics §8.4);
        /// derived from the live RectTransform, so no prefab numbers are hard-coded.
        /// </summary>
        public Vector3 TopWorldPosition()
        {
            if (transform is not RectTransform rt) return transform.position;
            float up = rt.rect.height * rt.lossyScale.y * (1f - rt.pivot.y);
            return rt.position + rt.up * up;
        }

        private void LateUpdate()
        {
            if (_billboardCamera == null)
            {
                _billboardCamera = Camera.main;
                if (_billboardCamera == null) return;
            }
            transform.forward = _billboardCamera.transform.forward;
        }
    }
}
