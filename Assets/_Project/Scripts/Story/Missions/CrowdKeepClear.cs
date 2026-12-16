using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// On a mission contact: the street crowd keeps off a circle around him (<see cref="PedestrianSpawner.AddKeepClear"/>), so
    /// nobody walks into him and stands stuck behind him while he waits, nor through the scene while he talks to the player.
    /// With the player close, the circle covers the two of them (the briefing's shots film both). Gone with the contact.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrowdKeepClear : MonoBehaviour
    {
        [Tooltip("Circle around the contact while he waits for the player.")]
        [Min(0.5f)] public float waitingRadius = 4f;
        [Tooltip("Circle around the contact and the player (from the point between them) once the player is this close.")]
        [Min(0.5f)] public float meetingRadius = 7f;
        [Min(1f)] public float meetingDistance = 12f;

        private int circle;

        private void OnEnable()
        {
            circle = PedestrianSpawner.AddKeepClear(transform.position, waitingRadius);
            Refresh();
        }

        private void OnDisable()
        {
            PedestrianSpawner.RemoveKeepClear(circle);
            circle = 0;
        }

        private void LateUpdate() => Refresh();

        private void Refresh()
        {
            if (circle == 0) return;
            Vector3 center = transform.position;
            float radius = waitingRadius;
            IGamePlayer player = GamePlayer.Current;
            if (player != null && player.transform != null)
            {
                Vector3 between = player.transform.position - center;
                between.y = 0f;
                if (between.magnitude < meetingDistance)
                {
                    center += between * 0.5f;
                    radius = meetingRadius;
                }
            }
            PedestrianSpawner.MoveKeepClear(circle, center, radius);
        }
    }
}
