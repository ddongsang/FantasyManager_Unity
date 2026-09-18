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
