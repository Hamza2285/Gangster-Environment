using UnityEngine;

namespace OpenworldCrime
{
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    [AddComponentMenu("Character/Female 025 Animation Preview")]
    public sealed class Female025AnimationPreview : MonoBehaviour
    {
        public AnimationClip idle, walk, run, dance, tPose;
        public Animator Animator => GetComponent<Animator>();
        public AnimationClip Clip(int index) => index == 0 ? idle : index == 1 ? walk : index == 2 ? run : index == 3 ? dance : tPose;
        public static string State(int index) => index == 0 ? "Idle" : index == 1 ? "Walk" : index == 2 ? "Run" : index == 3 ? "Dance" : "T-Pose";
        public void Play(int index)
        {
            var a = Animator;
            if (!a || !a.runtimeAnimatorController || !Clip(index)) return;
            a.speed = 1;
            a.CrossFadeInFixedTime(State(index), .12f, 0, 0);
        }
    }
}


