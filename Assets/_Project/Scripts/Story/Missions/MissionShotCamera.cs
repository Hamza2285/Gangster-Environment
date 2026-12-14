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

        /// <summary>Over the listener's shoulder onto the speaker's face (<paramref name="speakerHead"/> may be null).</summary>
        public static void FrameOverShoulder(Camera cam, Transform listener, Transform speaker, Transform speakerHead)
        {
            if (cam == null || listener == null || speaker == null) return;
            Vector3 toSpeaker = speaker.position - listener.position;
            toSpeaker.y = 0f;
            if (toSpeaker.sqrMagnitude < 0.01f) toSpeaker = listener.forward;
            toSpeaker.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, toSpeaker);
            Vector3 position = listener.position - toSpeaker * 1.25f + right * 0.55f + Vector3.up * 1.7f;
            Vector3 look = speakerHead != null ? speakerHead.position : speaker.position + Vector3.up * 1.6f;
            cam.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position));
        }
    }
}
