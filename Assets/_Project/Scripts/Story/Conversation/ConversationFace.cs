using UnityEngine;

namespace OpenworldCrime.Story.Conversation
{
    /// <summary>
    /// A character's mouth and eyelids during a conversation (one per character, added at run time by
    /// <see cref="ConversationPerformance"/>; not a Singleton). While this character speaks, the mouth follows the line:
    /// its shapes come from the words (<see cref="SpeechTimeline"/>), and when the line has a recording, how far it opens
    /// follows that recording's loudness, so it opens on syllables and shuts in the pauses. Blinks while the character is in a
    /// conversation. Writes through the <see cref="FaceRig"/> (blendshapes, or a jaw bone), eased, never snapped; when the
    /// conversation is over it eases back to rest and switches itself off, so it costs nothing in play.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(10010)]
    public class ConversationFace : MonoBehaviour
    {
        private const int VisemeCount = 15;
        private const int SampleCount = 256;

        [Header("Mouth")]
        [Tooltip("How far the mouth shapes go (1 = the model's full shapes, which read as shouting).")]
        [SerializeField, Range(0.2f, 1f)] private float mouthStrength = 0.68f;
        [Tooltip("How fast a shape comes in / goes out (per second). Lower = lazier mouth.")]
        [SerializeField, Min(1f)] private float attackRate = 24f;
        [SerializeField, Min(1f)] private float releaseRate = 15f;

        [Header("Recorded lines")]
        [Tooltip("Loudness (relative to the line's loudest moment so far) below which the mouth is shut / above which it is fully open.")]
        [SerializeField, Range(0f, 0.5f)] private float quietLevel = 0.07f;
        [SerializeField, Range(0.2f, 1f)] private float loudLevel = 0.5f;

        [Header("Blinks")]
        [SerializeField] private Vector2 blinkEverySeconds = new Vector2(2.4f, 5.5f);
        [SerializeField, Min(0.02f)] private float blinkCloseSeconds = 0.07f;
        [SerializeField, Min(0.02f)] private float blinkOpenSeconds = 0.13f;

        [Header("Brows")]
        [Tooltip("Brow lift on stressed syllables (0 = none).")]
        [SerializeField, Range(0f, 1f)] private float browLift = 0.3f;

        private readonly FaceRig rig = new FaceRig();
        private readonly SpeechTimeline timeline = new SpeechTimeline();
        private readonly float[] weights = new float[VisemeCount];
        private readonly float[] samples = new float[SampleCount];

        private Animator animator;
        private Transform head;
        private bool bound, engaged, speaking, fittedToClip;
        private string text;
        private float lineSeconds, clock;
        private AudioSource voice;
        private float peak, level;
        private Viseme lastVoiced = Viseme.AA;
        private float blink, blinkPhase = -1f, nextBlinkAt;
        private float brow;
        private float rebindAt;

        /// <summary>The mouth can move on this character.</summary>
        public bool HasMouth => rig.HasMouth;
        public bool HasBlink => rig.HasBlink;
        /// <summary>"visemes", "jaw blendshape", "jaw bone" or "none".</summary>
        public string MouthKind => rig.MouthKind;
        public bool IsSpeaking => speaking;
        /// <summary>How open the mouth is being driven right now (0..1): the head motion keys its emphasis to it, also on faces without a mouth.</summary>
        public float Emphasis { get; private set; }
        /// <summary>Summed viseme weight right now (for tests / logs).</summary>
        public float MouthAmount
        {
            get
            {
                float sum = 0f;
                for (int i = 1; i < VisemeCount; i++) sum += weights[i];
                return sum;
            }
        }

        /// <summary>Where somebody looking at this face should aim when the body has no head bone (null: unknown).</summary>
        public Transform LookAnchor => rig.LookAnchor;

        /// <summary>
        /// Finds the face again (the model or an outfit part was swapped). Cheap when nothing changed.
        /// <paramref name="characterAnimator"/> may be null (a seated driver figure): then only blendshapes are looked for.
        /// </summary>
        public void Bind(Animator characterAnimator)
        {
            Transform headBone = characterAnimator != null && characterAnimator.isHuman ? characterAnimator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (bound && characterAnimator == animator && headBone == head && rig.IsValid()) return;
            animator = characterAnimator;
            head = headBone;
            rig.Bind(transform, head, HeadFrame.FaceRotationLocal(animator, head));
            bound = true;
        }

        /// <summary>In a conversation (blinks run) or out of it (eases to rest, then switches off).</summary>
        public void SetEngaged(bool on)
        {
            engaged = on;
            if (on)
            {
                if (!enabled) nextBlinkAt = Time.unscaledTime + Random.Range(0.4f, blinkEverySeconds.y);
                enabled = true;
            }
            else StopSpeaking();
        }

        /// <summary>
        /// This character says <paramref name="line"/> over about <paramref name="seconds"/>. <paramref name="voiceSource"/>:
        /// the source the recording plays on, if there is one (may start playing a moment later; null = subtitle only).
        /// </summary>
        public void Speak(string line, float seconds, AudioSource voiceSource)
        {
            text = line;
            lineSeconds = Mathf.Max(0.5f, seconds);
            voice = voiceSource;
            clock = 0f;
            fittedToClip = false;
            peak = 0.02f;
            level = 0f;
            timeline.Build(text, lineSeconds, false);
            speaking = !timeline.IsEmpty;
            engaged = true;
            enabled = true;
            // People often blink as they start to speak.
            if (blinkPhase < 0f && Random.value < 0.35f) blinkPhase = 0f;
        }

        /// <summary>The recording of the line being spoken plays on <paramref name="voiceSource"/> (told after <see cref="Speak"/>).</summary>
        public void AttachVoice(AudioSource voiceSource)
        {
            if (speaking) voice = voiceSource;
        }

        public void StopSpeaking()
        {
            speaking = false;
            voice = null;
        }

        private void OnDisable()
        {
            for (int i = 0; i < VisemeCount; i++) weights[i] = 0f;
            blink = brow = Emphasis = 0f;
            blinkPhase = -1f;
            speaking = false;
            rig.Release();
        }

        private void LateUpdate()
        {
            if (!bound) { enabled = false; return; }
            if (!rig.IsValid())
            {
                // A model / outfit swap took the face away: look for the new one (not every frame).
                if (Time.unscaledTime < rebindAt) return;
                rebindAt = Time.unscaledTime + 0.5f;
                bound = false;
                Bind(animator);
                if (!rig.IsValid()) return;
            }
            float dt = Time.timeScale > 0f ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : 0f;

            Viseme target = Viseme.Sil;
            float targetWeight = 0f;
            if (speaking) SampleSpeech(dt, out target, out targetWeight);

            float open = 0f, total = 0f;
            for (int i = 0; i < VisemeCount; i++)
            {
                float goal = i == (int)target ? targetWeight * mouthStrength : 0f;
                float rate = goal > weights[i] ? attackRate : releaseRate;
                weights[i] += (goal - weights[i]) * (1f - Mathf.Exp(-rate * dt));
                if (weights[i] < 0.002f && goal == 0f) weights[i] = 0f;
                open += weights[i] * FaceRig.Openness((Viseme)i);
                total += weights[i];
            }
            Emphasis = mouthStrength > 0f ? Mathf.Clamp01(open / mouthStrength) : 0f;

            UpdateBlink(dt);
            float browGoal = speaking && Emphasis > 0.7f ? browLift : 0f;
            brow += (browGoal - brow) * (1f - Mathf.Exp(-(browGoal > brow ? 9f : 3f) * dt));
            if (brow < 0.003f && browGoal == 0f) brow = 0f;

            rig.Apply(weights, blink, brow);

            if (!engaged && !speaking && total <= 0f && blink <= 0f && brow <= 0f) enabled = false;
        }

        private void SampleSpeech(float dt, out Viseme viseme, out float weight)
        {
            clock += dt;
            bool recorded = voice != null && voice.isPlaying && voice.clip != null;
            if (recorded && !fittedToClip)
            {
                // The recording sets the pace: the words are spread over its length.
                timeline.Build(text, voice.clip.length, true);
                fittedToClip = true;
            }
            float time = recorded ? voice.time : clock;
            if (fittedToClip && !recorded) { viseme = Viseme.Sil; weight = 0f; return; }    // the recording is over

            timeline.Sample(time, out viseme, out weight);
            if (viseme != Viseme.Sil && FaceRig.Openness(viseme) > 0.3f) lastVoiced = viseme;
            if (!recorded) return;

            // How loud the voice is right now, against the loudest it has been in this line.
            voice.GetOutputData(samples, 0);
            float sum = 0f;
            for (int i = 0; i < SampleCount; i++) sum += samples[i] * samples[i];
            float rms = Mathf.Sqrt(sum / SampleCount);
            peak = Mathf.Max(rms, peak - peak * 0.25f * dt);
            if (peak < 0.004f) return;                                     // muted / inaudible: the words alone drive the mouth
            float now = Mathf.InverseLerp(quietLevel, loudLevel, rms / peak);
            level += (now - level) * (1f - Mathf.Exp(-(now > level ? 40f : 18f) * dt));
            if (viseme == Viseme.Sil)
            {
                // The words say "pause" but the voice is still going: keep the last open shape.
                viseme = lastVoiced;
                weight = 0.8f;
            }
            // Lips-shut sounds stay shut; everything else opens as far as the voice is loud.
            if (FaceRig.Openness(viseme) > 0.05f) weight *= Mathf.Lerp(0.05f, 1.15f, level);
            weight = Mathf.Min(weight, 1f);
        }

        private void UpdateBlink(float dt)
        {
            if (!rig.HasBlink) { blink = 0f; return; }
            if (blinkPhase < 0f)
            {
                blink = 0f;
                if (engaged && Time.unscaledTime >= nextBlinkAt) blinkPhase = 0f;
                return;
            }
            blinkPhase += dt;
            if (blinkPhase < blinkCloseSeconds) blink = blinkPhase / blinkCloseSeconds;
            else if (blinkPhase < blinkCloseSeconds + blinkOpenSeconds) blink = 1f - (blinkPhase - blinkCloseSeconds) / blinkOpenSeconds;
            else
            {
                blink = 0f;
                blinkPhase = -1f;
                // Now and then two blinks come close together.
                nextBlinkAt = Time.unscaledTime + (Random.value < 0.15f ? 0.18f : Random.Range(blinkEverySeconds.x, blinkEverySeconds.y));
            }
        }
    }
}
