using Invector.vCharacterController;
using OpenworldCrime.Player;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OpenworldCrime.Club
{
    using PlayerManager = OpenworldCrime.Player.PlayerManager; // SharedAssets has a global PlayerManager

    /// <summary>
    /// Holds the player (Jason or Mia) standing still while one Humanoid clip plays on his own Animator, the way
    /// <see cref="ClubPlayerSeating"/> holds him on a seat: input and the Invector controller are off, the body is frozen
    /// (<see cref="InvectorGamePlayer.SetPosed"/>, the caller owns the camera) and the controller is given back on
    /// <see cref="End"/>. Plain helper owned by the system that poses the player (the bar).
    /// </summary>
    public sealed class PlayerClipPose
    {
        public bool IsActive { get; private set; }
        public PlayerManager Player { get; private set; }
        public Animator Animator { get; private set; }
        public InvectorGamePlayer GamePlayer { get; private set; }

        private Behaviour controllerBehaviour;
        private Behaviour inputBehaviour;
        private bool rootMotionBefore;
        private RuntimeAnimatorController savedController;
        private PlayableGraph graph;
        private AnimationClipPlayable clipPlayable;

        /// <summary>Poses <paramref name="player"/> at <paramref name="position"/> facing <paramref name="yaw"/>; the clip starts paused at <paramref name="startTime"/>.</summary>
        public bool Begin(PlayerManager player, AnimationClip clip, float startTime, Vector3 position, float yaw)
        {
            if (IsActive || player == null || clip == null) return false;
            var gamePlayer = player.GetComponent<InvectorGamePlayer>();
            var animator = player.GetComponent<Animator>();
            if (gamePlayer == null || animator == null || !animator.isHuman) return false;

            Player = player;
            GamePlayer = gamePlayer;
            Animator = animator;
            player.SetInputLocked(true);
            controllerBehaviour = player.Controller;
            inputBehaviour = player.GetComponent<vThirdPersonInput>();
            if (controllerBehaviour != null) controllerBehaviour.enabled = false;
            if (inputBehaviour != null) inputBehaviour.enabled = false;
            rootMotionBefore = animator.applyRootMotion;
            animator.applyRootMotion = false;
            // The Invector controller's layers animate every bone and would override the clip, so it is taken off meanwhile.
            savedController = animator.runtimeAnimatorController;
            animator.runtimeAnimatorController = null;
            gamePlayer.SetPosed(true);
            player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));

            graph = PlayableGraph.Create(player.name + " Clip Pose");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
            clipPlayable = AnimationClipPlayable.Create(graph, clip);
            clipPlayable.SetApplyFootIK(false);
            clipPlayable.SetTime(startTime);
            clipPlayable.SetSpeed(0.0);
            output.SetSourcePlayable(clipPlayable);
            graph.Play();
            graph.Evaluate(0f); // pose applied now: no T-pose frame before the next animation update
            IsActive = true;
            return true;
        }

        /// <summary>Plays the clip from <paramref name="time"/> at <paramref name="speed"/> (0 holds the frame).</summary>
        public void Play(float time, float speed = 1f)
        {
            if (!IsActive) return;
            clipPlayable.SetTime(time);
            clipPlayable.SetTime(time); // twice: no blend from the previous frame
            clipPlayable.SetSpeed(speed);
        }

        /// <summary>Gives the player back his controller, facing <paramref name="yaw"/> with the camera behind him.</summary>
        public void End(float yaw)
        {
            if (!IsActive) return;
            IsActive = false;
            if (graph.IsValid()) graph.Destroy();
            if (Animator != null)
            {
                Animator.runtimeAnimatorController = savedController;
                Animator.applyRootMotion = rootMotionBefore;
            }
            savedController = null;
            if (controllerBehaviour != null) controllerBehaviour.enabled = true;
            if (inputBehaviour != null) inputBehaviour.enabled = true;
            if (GamePlayer != null) GamePlayer.SetPosed(false, yaw);
            if (Player != null) Player.SetInputLocked(false);
            Player = null;
            Animator = null;
            GamePlayer = null;
        }
    }
}
