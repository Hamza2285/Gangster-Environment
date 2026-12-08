using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>Something in the interrogation room that <see cref="StoryCue"/>s can address by <see cref="Id"/>.</summary>
    public abstract class StoryCueTarget : MonoBehaviour
    {
        [Tooltip("Name the story data uses for this (e.g. Jason, Moreno, Door, Folder).")]
        [SerializeField] private string id = "";
        [Tooltip("Optional: plays the cues' sounds here (3D). Empty: the director's sound source.")]
        [SerializeField] private AudioSource soundSource;

        public string Id => id;
        public AudioSource SoundSource => soundSource;

        /// <summary>Where cameras / eyes aim when this is the target of a look.</summary>
        public virtual Transform FocusPoint => transform;

        /// <summary>Carries out a cue. <paramref name="director"/> resolves anchor names.</summary>
        public abstract void Handle(StoryCue cue, StoryDirector director);

        /// <summary>Snaps any motion in progress to its end (the scene was skipped / a shot was cut short).</summary>
        public virtual void Settle() { }

        protected static float Smooth(float t) => t * t * (3f - 2f * t);
    }
}
