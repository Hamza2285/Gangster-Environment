using UnityEngine;

namespace OpenworldCrime.Interiors
{
    /// <summary>
    /// Where the street door of each "hivizcayne" tower goes (the door that takes the player up to the parachute roof).
    /// The towers are one model turned 0 / 90 / 270 degrees; spots are measured once on the un-rotated reference tower and
    /// carried over through each tower's position and yaw (same convention as the editor's HivizcayneRoofLayout).
    /// The reference tower's front (south, shop windows) faces a road only for the towers that stand un-rotated; the turned ones
    /// have it on a back alley or a parking lot, where the door could not be seen from the road. Those use the podium's east face
    /// instead, which faces a road for all of them: a 4 m flat wall between the car-park entrance and the first shop window.
    /// Used by RooftopAccessBuilder (editor) and by <see cref="RooftopStreetDoorRelocator"/> (run time, until the scene is rebuilt).
    /// </summary>
    public static class RooftopStreetDoors
    {
        /// <summary>The un-rotated reference tower's pivot (world x / z).</summary>
        public static readonly Vector2 ReferencePivot = new Vector2(-242.33f, 21.97f);

        /// <summary>Street door on the reference tower's east face (world x / z of the wall, door facing +x).</summary>
        public static readonly Vector2 EastDoorWall = new Vector2(-195.21f, 17.37f);

        /// <summary>Towers whose front does not face a road: their street door goes on the east face.</summary>
        public static readonly string[] EastDoorTowers = { "hivizcayne (2)", "hivizcayne (3)", "hivizcayne (4)", "hivizcayne (5)" };

        public static bool UsesEastDoor(string towerName) => System.Array.IndexOf(EastDoorTowers, towerName) >= 0;

        /// <summary>The east street door's wall point (at the tower's base height) and its outward facing, for this tower.</summary>
        public static void EastDoor(Transform tower, out Vector3 wall, out Vector3 facing)
        {
            Quaternion yaw = Quaternion.Euler(0f, tower.eulerAngles.y, 0f);
            Vector2 local = EastDoorWall - ReferencePivot;
            wall = tower.position + yaw * new Vector3(local.x, 0f, local.y);
            facing = yaw * Vector3.right;
        }

        /// <summary>Ground under a street point (highest solid surface from 3 m above the base), or the base height.</summary>
        public static float GroundY(Vector3 point, float baseY)
        {
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(point.x, baseY + 3f, point.z), Vector3.down, 10f, ~(1 << 2), QueryTriggerInteraction.Ignore);
            float best = float.NaN;
            foreach (RaycastHit hit in hits)
                if (float.IsNaN(best) || hit.point.y > best) best = hit.point.y;
            return float.IsNaN(best) ? baseY : best;
        }
    }
}
