using FantasyManager.Core;
using Unity.Cinemachine;
using UnityEngine;

namespace FantasyManager.Match
{
    /// <summary>
    /// Feeds spawned HeroView transforms into a CinemachineTargetGroup so a
    /// Group Framing vcam auto-frames the whole fight (match-flow spec §9).
    /// v1 keeps dead heroes in the group — removing them on death is a v2
    /// camera-polish item (spec §9, "유지해도 무방").
    /// </summary>
    public class SpectatorCameraRig : MonoBehaviour
    {
        [SerializeField] private CinemachineTargetGroup _targetGroup;
        [SerializeField] private float _memberWeight = 1f;
        [SerializeField] private float _memberRadius = 1f;
        [SerializeField] private CinemachineGroupFraming _framing;
        [Tooltip("Zoom OFF: closest dolly from the vcam's start position (negative = pulled back). TODO tune")]
        [SerializeField] private float _wideDolly = -10f;
        [Tooltip("Zoom ON: closest dolly from the vcam's start position (negative = pulled back). TODO tune")]
        [SerializeField] private float _closeDolly = -4f;
        [Tooltip("Lowest FOV Group Framing may use; matches the vcam lens so framing moves the camera instead of zooming the lens.")]
        [SerializeField] private float _minFov = 60f;

        public bool CloseUp { get; private set; }

        private void Awake()
        {
            if (_framing == null)
            {
                Log.Warn($"{name}: SpectatorCameraRig has no CinemachineGroupFraming assigned — camera zoom is unlimited.");
                return;
            }

            _framing.FovRange.x = _minFov;
            ApplyDollyLimit();
        }

        /// <summary>Switches between the full view and the closer view (match-flow spec §9).</summary>
        public void SetCloseUp(bool closeUp)
        {
            CloseUp = closeUp;
            ApplyDollyLimit();
        }

        private void ApplyDollyLimit()
        {
            if (_framing != null) _framing.DollyRange.y = CloseUp ? _closeDolly : _wideDolly;
        }

        public void AddTarget(Transform target)
        {
            if (_targetGroup == null || target == null) return;
            _targetGroup.AddMember(target, _memberWeight, _memberRadius);
        }

        public void Clear()
        {
            if (_targetGroup == null) return;
            _targetGroup.Targets.Clear();
        }
    }
}
