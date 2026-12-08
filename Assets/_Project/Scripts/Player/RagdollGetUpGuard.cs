using Invector;
using Invector.vCharacterController;
using UnityEngine;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Makes sure the player gets back up after Invector's ragdoll (thrown out of a car, off a bike, run over...).
    /// Invector's vRagdoll only lets the character stand up once its stabilizer coroutine has seen the chest come to rest; that
    /// coroutine waits with WaitForEndOfFrame, which does not always resume (seen in the editor: end-of-frame coroutines stopped
    /// running, and the player stayed on the ground until the vehicle bail's 15 s timeout, or for good after other knock-downs).
    /// This applies the same rule without the end-of-frame wait: once the ragdoll has been down at least Invector's own 2 s and the
    /// chest has stayed under Invector's 0.1 m/s for <see cref="restSeconds"/>, the stabilizer is marked done, and Invector's own
    /// get-up (stand-up animation, control back) runs as usual. Normally the stabilizer finishes first and this does nothing.
    /// Never touches a dead character or one Invector keeps down on purpose (senseless time). Added at run time to each playable
    /// character by <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/>; idle (early return) while not ragdolled.
    /// </summary>
    [DisallowMultipleComponent]
    public class RagdollGetUpGuard : MonoBehaviour
    {
        // Invector's vRagdoll: the stabilizer starts after 2 s and accepts a chest speed up to 0.1 m/s.
        private const float InvectorStabilizerDelay = 2f;
        private const float InvectorRestSpeed = 0.1f;

        [Tooltip("Seconds the chest must stay at rest before the get-up is let through (gives Invector's own check the first go).")]
        [SerializeField, Min(0.05f)] private float restSeconds = 0.35f;

        private vRagdoll ragdoll;
        private vICharacter character;
        private Rigidbody chest;
        private float downSince = -1f;
        private float restingFor;

        private void Awake()
        {
            ragdoll = GetComponent<vRagdoll>();
            character = GetComponent<vICharacter>();
            Animator animator = GetComponent<Animator>();
            Transform chestBone = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
            chest = chestBone != null ? chestBone.GetComponent<Rigidbody>() : null;
            if (ragdoll == null || chest == null) enabled = false;
        }

        private void Update()
        {
            if (!ragdoll.isActive || !ragdoll.inStabilize || ragdoll.keepRagdolled || (character != null && character.isDead))
            {
                downSince = -1f;
                restingFor = 0f;
                return;
            }
            if (downSince < 0f) downSince = Time.time;
            restingFor = chest.linearVelocity.magnitude <= InvectorRestSpeed ? restingFor + Time.deltaTime : 0f;
            if (Time.time - downSince < InvectorStabilizerDelay || restingFor < restSeconds) return;
            ragdoll.inStabilize = false; // vRagdoll.FixedUpdate now starts its normal get-up
            downSince = -1f;
            restingFor = 0f;
        }
    }
}
