using Invector.vCharacterController;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Moves the played character through a cutscene while his input is locked (added at run time, one per character): a straight
    /// run, then a leap. It sets the Rigidbody's velocity after Invector's own step, so his ground check, gravity, jump and fall
    /// (and the skydiving pose of <c>PlayerFreeFall</c>) keep working. <see cref="Stop"/> hands him back at the speed he has.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(1100)] // after Invector and SmoothPlayerMotion
    public class CutsceneRunner : MonoBehaviour
    {
        private vThirdPersonController controller;
        private Rigidbody body;
        private Vector3 flatVelocity;
        private Quaternion facing;
        private bool active;
        private float riseTo;
        private bool leap;

        public static CutsceneRunner On(Transform character)
        {
            if (character == null) return null;
            CutsceneRunner runner = character.GetComponent<CutsceneRunner>();
            if (runner == null) runner = character.gameObject.AddComponent<CutsceneRunner>();
            runner.controller = character.GetComponent<vThirdPersonController>();
            runner.body = character.GetComponent<Rigidbody>();
            return runner;
        }

        /// <summary>Runs along <paramref name="direction"/> (flat) at <paramref name="speed"/> m/s until told otherwise.</summary>
        public void Run(Vector3 direction, float speed)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.001f || body == null) return;
            direction.Normalize();
            flatVelocity = direction * speed;
            facing = Quaternion.LookRotation(direction);
            active = enabled = true;
        }

        /// <summary>Jumps off in the direction he runs, going up at <paramref name="up"/> m/s.</summary>
        public void Leap(float speed, float up)
        {
            if (body == null || !active) return;
            flatVelocity = flatVelocity.normalized * speed;
            riseTo = up;
            leap = true;
            if (controller == null) return;
            controller.input = Vector3.forward;   // the running jump, not the one from standing
            controller.Jump();
            controller.input = Vector3.zero;
        }

        public void Stop()
        {
            active = leap = false;
            enabled = false;
        }

        private void FixedUpdate()
        {
            if (!active || body == null || body.isKinematic) return;
            Vector3 v = body.linearVelocity;
            float y = v.y;
            if (leap)
            {
                y = riseTo;
                leap = false;
            }
            body.linearVelocity = new Vector3(flatVelocity.x, y, flatVelocity.z);
            body.MoveRotation(facing);
            transform.rotation = facing;
        }
    }
}
