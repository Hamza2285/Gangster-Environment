using System.Collections.Generic;
using UnityEngine;

namespace OpenworldCrime.Racing
{
    /// <summary>
    /// The race's route on the minimap and the full map: the same line as the GPS (the city's GameMapUI draws it), from the player
    /// to the finish, or on a circuit to the end of the lap and round again while laps are left. Looked at a few times a second.
    /// </summary>
    [DisallowMultipleComponent]
    public class RaceRouteMapView : MonoBehaviour
    {
        [SerializeField] private RaceManager manager;

        private readonly List<Vector3> points = new List<Vector3>();
        private GameMapUI map;
        private float nextRefresh;
        private int shownIndex = -1, shownLap = -1;

        private void Start()
        {
            map = GameMapUI.Instance;
            if (manager == null || map == null)
            {
                Debug.LogWarning($"[{nameof(RaceRouteMapView)}] No race manager or GameMapUI; the race route is not drawn on the map.", this);
                enabled = false;
                return;
            }
            manager.OnStateChanged += HandleState;
            enabled = false;
        }

        private void OnDestroy()
        {
            if (manager != null) manager.OnStateChanged -= HandleState;
        }

        private void HandleState(RaceState state)
        {
            bool on = state == RaceState.Countdown || state == RaceState.Racing;
            shownIndex = shownLap = -1;
            if (on) Refresh();
            else map.SetFixedRoute(null);
            enabled = on;
        }

        private void Update()
        {
            if (Time.time < nextRefresh) return;
            nextRefresh = Time.time + 0.25f;
            Refresh();
        }

        private void Refresh()
        {
            RaceDefinition race = manager.CurrentRace;
            if (race == null || map == null) return;
            int at = manager.PlayerRouteIndex, lap = manager.CurrentLap;
            if (at == shownIndex && lap == shownLap) return;
            shownIndex = at;
            shownLap = lap;
            Vector3[] route = race.RoutePoints;
            points.Clear();
            for (int i = Mathf.Max(0, at); i < route.Length; i++) points.Add(route[i]);
            if (race.IsCircuit)
            {
                // The last lap ends at the start line; before that the next lap follows on.
                int more = lap < race.Laps ? at : 1;
                for (int i = 0; i < more && i < route.Length; i++) points.Add(route[i]);
            }
            map.SetFixedRoute(points);
        }
    }
}
