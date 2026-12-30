using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// The camera of a story mission's face-to-face dialogue (one per mission, plain object): a temporary camera set up like the
    /// game camera (the game camera is paused meanwhile) and over-the-shoulder framing onto the speaker. Shared by the story missions.
    /// </summary>
    public sealed class MissionShotCamera
    {
        private Camera shot;
        private Camera hiddenMain;

        public Camera Camera => shot;

        /// <summary>Creates the shot camera (if not there yet) and pauses the game camera.</summary>
        public Camera Begin(float fieldOfView = 38f)
        {
            if (shot != null) return shot;
            Camera main = Camera.main;
            var go = new GameObject("Mission Shot Camera");
            shot = go.AddComponent<Camera>();
            if (main != null)
            {
                shot.CopyFrom(main);
                UniversalAdditionalCameraData source = main.GetUniversalAdditionalCameraData();
                UniversalAdditionalCameraData target = shot.GetUniversalAdditionalCameraData();
                target.renderPostProcessing = source.renderPostProcessing;
                target.antialiasing = source.antialiasing;
                target.renderShadows = source.renderShadows;
                main.enabled = false;
                hiddenMain = main;
            }
            shot.targetTexture = null;
            shot.fieldOfView = fieldOfView;
            return shot;
        }

        /// <summary>Removes the shot camera and gives the game camera back. Safe to call when no shot is on.</summary>
        public void End()
        {
            if (hiddenMain != null) hiddenMain.enabled = true;
            hiddenMain = null;
            if (shot != null) Object.Destroy(shot.gameObject);
            shot = null;
        }

        /// <summary>A place to look at a shop's door from: across the street, a little to one side, the first spot with a clear view
        /// of it (nothing solid between). <paramref name="street"/> is the way out of the door.</summary>
        public static Vector3 DoorPosition(Vector3 door, Vector3 street, Vector3 look)
        {
            Vector3 side = Vector3.Cross(Vector3.up, street);
            const int solid = ~((1 << 2) | (1 << 8) | (1 << 9) | (1 << 15) | (1 << 19));   // not triggers-only, traffic, player, body parts, cars
            foreach (float d in new[] { 13f, 10f, 7f })
                foreach (float s in new[] { 4f, -4f, 0f, 8f, -8f })
                {
                    Vector3 p = door + street * d + side * s + Vector3.up * 4.5f;
                    if (!Physics.Linecast(p, look + street * 1.2f, solid, QueryTriggerInteraction.Ignore)) return p;
                }
            return door + street * 7f + Vector3.up * 4.5f;
        }

        private static readonly Vector3[] ShoulderOffsets =
        {
            new Vector3(0.55f, 1.7f, -1.25f), new Vector3(-0.55f, 1.7f, -1.25f), new Vector3(0.5f, 1.75f, -0.7f),
            new Vector3(-0.5f, 1.75f, -0.7f), new Vector3(0.5f, 2.4f, -1.3f),
        };

        private static readonly RaycastHit[] Hits = new RaycastHit[24];

        // Nothing solid between a camera place and a point, people left out (the cast; a passer-by walks on).
        private static bool Clear(Vector3 from, Vector3 to, params Transform[] cast)
        {
            const float radius = 0.2f;
            Vector3 d = to - from;
            float length = d.magnitude - radius * 2f;
            if (length <= 0.1f) return true;
            const int mask = ~(1 << 2);
            foreach (Collider inside in Physics.OverlapSphere(from, 0.3f, mask, QueryTriggerInteraction.Ignore))
                if (Solid(inside, cast)) return false;
            int n = Physics.SphereCastNonAlloc(from, radius, d.normalized, Hits, length, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Solid(Hits[i].collider, cast)) return false;
            return true;
        }

        private static bool Solid(Collider hit, Transform[] cast)
        {
            if (hit == null || hit is CharacterController) return false;
            foreach (Transform t in cast) if (t != null && hit.transform.IsChildOf(t)) return false;
            return hit.GetComponentInParent<MissionNpc>() == null;
        }

        /// <summary><paramref name="position"/>, or the first place near it (higher, beside it, closer) from which the heads of
        /// everybody in <paramref name="cast"/> are seen; the one that sees most of them when none sees all.</summary>
        public static Vector3 ClearPosition(Vector3 position, Vector3 lookAt, Transform[] cast)
        {
            Vector3 toward = lookAt - position;
            toward.y = 0f;
            float distance = toward.magnitude;
            if (distance < 0.5f || cast == null) return position;
            toward /= distance;
            Vector3 side = Vector3.Cross(Vector3.up, toward);
            Vector3 best = position;
            int bestSeen = -1, people = 0;
            foreach (Transform t in cast) if (t != null) people++;
            foreach (float closer in new[] { 0f, 0.3f, 0.5f })
                foreach (float up in new[] { 0f, 1f, 2f })
                    foreach (float across in new[] { 0f, 2f, -2f, 4f, -4f })
                    {
                        Vector3 at = position + toward * (distance * closer) + Vector3.up * up + side * (across * (1f - closer));
                        int seen = 0;
                        foreach (Transform t in cast) if (t != null && Clear(at, t.position + Vector3.up * 1.5f, cast)) seen++;
                        if (seen <= bestSeen) continue;
                        bestSeen = seen;
                        best = at;
                        if (seen == people) return best;
                    }
            return best;
        }

        /// <summary>Over the listener's shoulder onto the speaker's face (<paramref name="speakerHead"/> may be null).</summary>
        public static void FrameOverShoulder(Camera cam, Transform listener, Transform speaker, Transform speakerHead)
        {
            if (cam == null || listener == null || speaker == null) return;
            Vector3 toSpeaker = speaker.position - listener.position;
            toSpeaker.y = 0f;
            if (toSpeaker.sqrMagnitude < 0.01f) toSpeaker = listener.forward;
            toSpeaker.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toSpeaker);
            Vector3 look = speakerHead != null ? speakerHead.position : speaker.position + Vector3.up * 1.6f;
            // Something in the way over the right shoulder: over the left one, then closer, then from above.
            Vector3 position = Vector3.zero;
            for (int i = 0; i < ShoulderOffsets.Length; i++)
            {
                Vector3 o = ShoulderOffsets[i];
                Vector3 at = listener.position + toSpeaker * o.z + right * o.x + Vector3.up * o.y;
                if (i == 0) position = at;
                if (!Clear(at, look, listener, speaker)) continue;
                position = at;
                break;
            }
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position));
        }
    }
}
