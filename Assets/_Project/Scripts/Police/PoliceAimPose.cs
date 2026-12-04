using OpenworldCrime.Pedestrians;
using UnityEngine;

namespace OpenworldCrime.Police
{
    /// <summary>
    /// Makes an officer with his gun out look at the suspect and point the barrel at him (added to each pooled officer by
    /// <see cref="PoliceFieldRules"/>; per-instance).
    /// - Head: the locomotion idle looks around, and the arms layer does not cover the head. Look-at IK holds it on the suspect.
    /// - Gun: <see cref="PoliceOfficerUnit"/> measures its hand IK offset once. Measured while the officer is off camera (animator
    ///   culled) it is wrong for good and the pistol points up to 20 degrees aside. The wrist is set from the real barrel instead.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public class PoliceAimPose : MonoBehaviour
    {
        [Tooltip("Animator layer with the pistol pose (its weight shows whether the gun is out).")]
        [SerializeField, Min(0)] private int armsLayer = 1;
        [SerializeField, Range(0f, 1f)] private float headWeight = 1f;
        [SerializeField, Range(0f, 1f)] private float bodyWeight = 0.1f;
        [Tooltip("0 = the head may turn any amount, 1 = not at all.")]
        [SerializeField, Range(0f, 1f)] private float headClamp = 0.4f;
        [Tooltip("Steepest the barrel goes up or down (rise per metre).")]
        [SerializeField, Min(0.05f)] private float maxSlope = 0.6f;

        private Animator animator;
        private PoliceOfficerUnit unit;
        private HumanoidHitReaction hitReaction;
        private Transform hand;
        private Transform muzzle;
        // The barrel in the hand bone's space: fixed, the pistol is a child of the hand.
        private Quaternion barrelInHand;
        private bool valid;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            unit = GetComponent<PoliceOfficerUnit>();
            hitReaction = GetComponent<HumanoidHitReaction>();
            var sidearm = GetComponentInChildren<PoliceSidearm>(true);
            valid = animator != null && animator.isHuman && unit != null && sidearm != null;
            if (valid)
            {
                hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                muzzle = sidearm.Muzzle;
                valid = hand != null && muzzle.IsChildOf(hand);
            }
            if (!valid)
            {
                Debug.LogWarning($"[{nameof(PoliceAimPose)}] '{name}' has no humanoid right hand with a pistol in it. He aims without correction.", this);
                enabled = false;
                return;
            }
            barrelInHand = Quaternion.Inverse(hand.rotation) * muzzle.rotation;
        }

        // How far the gun is up (0 = not aiming, or falling / staggering / in a car).
        private float AimWeight()
        {
            if (!valid || !unit.IsStanding || WantedManager.Instance == null) return 0f;
            if (unit.State != PoliceOfficerUnit.UnitState.Pursue && unit.State != PoliceOfficerUnit.UnitState.Engage) return 0f;
            if (hitReaction != null && hitReaction.enabled) return 0f;
            return animator.GetLayerWeight(armsLayer);
        }

        private static Vector3 Target(WantedManager wanted, float height) =>
            wanted.PlayerTarget.position + Vector3.up * (wanted.PlayerInVehicle ? 1f : height);

        private void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != armsLayer) return;
            float weight = AimWeight();
            animator.SetLookAtWeight(weight, bodyWeight, headWeight, 0f, headClamp);
            if (weight > 0f) animator.SetLookAtPosition(Target(WantedManager.Instance, 1.5f));
        }

        private void LateUpdate()
        {
            float weight = AimWeight();
            if (weight <= 0.01f) return;
            Vector3 direction = Target(WantedManager.Instance, 1.2f) - muzzle.position;
            float flat = new Vector2(direction.x, direction.z).magnitude;
            if (flat < 0.3f) return;
            direction.y = Mathf.Clamp(direction.y, -maxSlope * flat, maxSlope * flat);
            Quaternion aimed = Quaternion.LookRotation(direction, Vector3.up) * Quaternion.Inverse(barrelInHand);
            hand.rotation = Quaternion.Slerp(hand.rotation, aimed, weight);
        }
    }
}
