using System.Collections;
using UnityEngine;

namespace OpenworldCrime.Story
{
    /// <summary>
    /// A prop a story scene moves (the folder, the photo, the door): placed, carried, slid across the table, swung on a
    /// hinge, shown or hidden. Driven only by <see cref="StoryCue"/>s from the <see cref="StoryDirector"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryProp : StoryCueTarget
    {
        [Header("Hinge (doors)")]
        [Tooltip("A point on the hinge line (an empty in the scene, not a child of the prop). Empty: the prop does not swing.")]
        [SerializeField] private Transform hinge;
        [SerializeField] private Vector3 hingeAxis = Vector3.up;

        private Renderer[] renderers;
        private Coroutine motion;
        private Vector3 closedPosition;
        private Quaternion closedRotation;
        private float swingAngle;
        private Transform settleTo;        // where a MoveTo ends (for Settle)
        private float settleSwing = float.NaN;

        private void Awake()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            closedPosition = transform.position;
            closedRotation = transform.rotation;
        }

        public override void Handle(StoryCue cue, StoryDirector director)
        {
            switch (cue.action)
            {
                case StoryCueAction.PlaceAt:
                    {
                        Transform at = director.Resolve(cue.anchor);
                        if (at == null) return;
                        Stop();
                        transform.SetParent(null, true);
                        transform.SetPositionAndRotation(at.position, at.rotation);
                        break;
                    }
                case StoryCueAction.AttachTo:
                    {
                        Transform at = director.Resolve(cue.anchor);
                        if (at == null) return;
                        Stop();
                        transform.SetParent(at, true);
                        break;
                    }
                case StoryCueAction.MoveTo:
                    {
                        Transform at = director.Resolve(cue.anchor);
                        if (at == null) return;
                        Stop();
                        transform.SetParent(null, true);
                        settleTo = at;
                        motion = StartCoroutine(MoveRoutine(at, Mathf.Max(0.01f, cue.duration), cue.value));
                        break;
                    }
                case StoryCueAction.Swing:
                    if (hinge == null)
                    {
                        Debug.LogWarning($"[{nameof(StoryProp)}] '{name}' has no hinge to swing on.", this);
                        return;
                    }
                    Stop();
                    settleSwing = cue.value;
                    motion = StartCoroutine(SwingRoutine(cue.value, Mathf.Max(0.01f, cue.duration)));
                    break;
                case StoryCueAction.Show:
                case StoryCueAction.Hide:
                    foreach (var r in renderers) if (r != null) r.enabled = cue.action == StoryCueAction.Show;
                    break;
            }
        }

        public override void Settle()
        {
            if (motion == null) return;
            StopCoroutine(motion);
            motion = null;
            if (settleTo != null) transform.SetPositionAndRotation(settleTo.position, settleTo.rotation);
            if (!float.IsNaN(settleSwing)) ApplySwing(settleSwing);
            settleTo = null;
            settleSwing = float.NaN;
        }

        private void Stop()
        {
            if (motion != null) StopCoroutine(motion);
            motion = null;
            settleTo = null;
            settleSwing = float.NaN;
        }

        private IEnumerator MoveRoutine(Transform to, float seconds, float arc)
        {
            Vector3 fromPosition = transform.position;
            Quaternion fromRotation = transform.rotation;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float k = Smooth(t / seconds);
                Vector3 p = Vector3.Lerp(fromPosition, to.position, k) + Vector3.up * (arc * 4f * k * (1f - k));
                transform.SetPositionAndRotation(p, Quaternion.Slerp(fromRotation, to.rotation, k));
                yield return null;
            }
            transform.SetPositionAndRotation(to.position, to.rotation);
            motion = null;
            settleTo = null;
        }

        private IEnumerator SwingRoutine(float angle, float seconds)
        {
            float from = swingAngle;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                ApplySwing(Mathf.Lerp(from, angle, Smooth(t / seconds)));
                yield return null;
            }
            ApplySwing(angle);
            motion = null;
            settleSwing = float.NaN;
        }

        private void ApplySwing(float angle)
        {
            swingAngle = angle;
            Quaternion turn = Quaternion.AngleAxis(angle, hingeAxis);
            Vector3 pivot = hinge.position;
            transform.SetPositionAndRotation(pivot + turn * (closedPosition - pivot), turn * closedRotation);
        }
    }
}
