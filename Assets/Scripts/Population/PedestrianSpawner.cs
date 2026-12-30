using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Mirrors the traffic strategy for people: walkers exist only inside the car spawner's disc around
// the player, are never placed where the camera can see them appear, and are only rendered inside
// the same view radius the cars use. They move only along the baked footpath lanes.
[RequireComponent(typeof(FootpathLaneNetwork))]
public class PedestrianSpawner : MonoBehaviour
{
    const float SlotSpacing = 3f;
    const float SlotCellSize = 40f;
    const float MinSpawnGap = 4f;
    const float AvoidRange = 3.5f;
    const float ClearWidth = 0.8f;
    const float ComfortDistance = 1.4f;
    const float MinSeparation = 0.65f;
    const float MaxLateral = 0.85f;
    const float GroupCheckSeconds = 0.6f;
    const float GroupGatherRange = 5f;
    const float GroupClearance = 2.2f;
    const float ArriveTimeout = 9f;

    // Height of a person's body centre above their feet (aim lines, bullet paths).
    public const float BodyCenterHeight = 0.9f;

    [Header("References")]
    public GameObject[] peoplePrefabs;
    public TSTrafficSpawner carSpawner;
    public TrafficViewRadius viewRadius;

    [Header("Density")]
    [Tooltip("Scale the number of people to the number of cars in the same areas.")]
    public bool matchCarDensity = true;
    [Tooltip("People per car when matching car density (2 = twice as many people as cars in the same area).")]
    public float peoplePerCar = 2f;
    [Tooltip("Pool size; also the active count when not matching car density.")]
    public int amount = 240;
    public float spawnRadius = 220f;

    [Header("Spawn rules")]
    public float minSpawnDistanceFromCamera = 40f;
    [Tooltip("Extra viewport margin treated as 'on screen', so people don't appear just past the screen edge.")]
    public float viewportMargin = 0.25f;
    public float walkSpeedMin = 1.1f;
    public float walkSpeedMax = 1.6f;
    [Tooltip("Only people this close to the camera cast shadows.")]
    public float shadowDistance = 60f;

    [Header("Panic")]
    [Tooltip("NavMesh over roads, footpaths and plazas; loaded only while someone is off their lane.")]
    public NavMeshData panicNavMesh;
    [Tooltip("Defaults to the player's CharacterController.")]
    public Transform player;
    public bool panicWhenPlayerNear = true;
    public float panicTriggerRadius = 12f;
    [Tooltip("Fleeing people keep running while the player is within this distance.")]
    public float calmDistance = 30f;
    public float panicDurationMin = 8f;
    public float panicDurationMax = 14f;
    public float runSpeedMin = 3.5f;
    public float runSpeedMax = 5f;
    [Tooltip("Seconds the panic NavMesh stays loaded after everyone is back on their lanes.")]
    public float panicNavMeshUnloadDelay = 10f;

    [Header("Public life")]
    [Tooltip("Share of people standing in conversations at any moment.")]
    [Range(0f, 0.6f)] public float talkingShare = 0.25f;
    [Tooltip("Share of people pausing alone at any moment.")]
    [Range(0f, 0.3f)] public float waitingShare = 0.06f;
    public float talkSecondsMin = 12f;
    public float talkSecondsMax = 30f;
    public float waitSecondsMin = 6f;
    public float waitSecondsMax = 14f;
    [Tooltip("How long someone keeps walking before they may stop again.")]
    public float standCooldownMin = 30f;
    public float standCooldownMax = 80f;

    [Header("Budget")]
    public int instantiatePerFrame = 10;
    public int spawnAttemptsPerFrame = 40;
    public int peopleCheckedPerFrame = 30;

    private FootpathLaneNetwork _network;
    private readonly List<PedestrianWalker> _active = new List<PedestrianWalker>();
    private readonly Queue<PedestrianWalker> _inactive = new Queue<PedestrianWalker>();
    private List<PedestrianWalker>[] _laneWalkers;
    private Transform _poolRoot;
    private Transform _activeRoot;
    private int _created;
    private int _cursor;
    private int _targetActive;
    private int _targetInView;
    private int _peopleInView;
    private float _retargetTimer;
    private NavMeshDataInstance _panicNavMeshInstance;
    private float _lastOffLaneTime;
    private int _offLaneCount;
    private int _carSensorLayer = -1;
    private readonly List<StandingGroup> _groups = new List<StandingGroup>();
    private readonly List<PedestrianWalker> _partners = new List<PedestrianWalker>();
    private readonly List<int> _slotsNear = new List<int>();
    private readonly Vector3[] _spots = new Vector3[3];
    private readonly Collider[] _overlap = new Collider[8];
    private float _groupTimer;
    private int _maxAmount = int.MaxValue;

    public int CarSensorLayer
    {
        get
        {
            if (_carSensorLayer >= 0) return _carSensorLayer;
            _carSensorLayer = LayerMask.NameToLayer("Player");
            if (carSpawner != null && carSpawner.cars.Length > 0 && carSpawner.cars[0].cars != null)
            {
                var ai = carSpawner.cars[0].cars.GetComponent<TSTrafficAI>();
                int mask = ai != null ? ai.playerLayer.value : 0;
                for (int i = 0; i < 32; i++)
                    if ((mask & (1 << i)) != 0) { _carSensorLayer = i; break; }
            }
            if (_carSensorLayer < 0) _carSensorLayer = 0;
            return _carSensorLayer;
        }
    }

    // Candidate spawn points along every lane, bucketed by area.
    private int[] _slotLane;
    private float[] _slotDistance;
    private Vector3[] _slotPosition;
    private readonly Dictionary<Vector2Int, List<int>> _slotCells = new Dictionary<Vector2Int, List<int>>();
    private readonly List<int> _slotsInDisc = new List<int>();
    private readonly List<int> _slotsInView = new List<int>();

    private Camera Cam
    {
        get { return viewRadius != null && viewRadius.targetCamera != null ? viewRadius.targetCamera : Camera.main; }
    }

    private Vector3 Center
    {
        get { return carSpawner != null ? carSpawner.transform.position : Cam.transform.position; }
    }

    private float VisibleRadius
    {
        get { return viewRadius != null ? viewRadius.visibleRadius : 160f; }
    }

    private float HideMargin
    {
        get { return viewRadius != null ? viewRadius.hideMargin : 25f; }
    }

    private int OutsideTarget
    {
        get { return Mathf.Max(0, _targetActive - _targetInView); }
    }

    private void Start()
    {
        _network = GetComponent<FootpathLaneNetwork>();
        if (matchCarDensity && carSpawner != null)
        {
            amount = Mathf.Min(_maxAmount, Mathf.CeilToInt(carSpawner.amount * peoplePerCar));
            spawnRadius = carSpawner.maxDistance;
        }
        _targetActive = matchCarDensity ? 0 : amount;
        _targetInView = matchCarDensity ? 0 : amount;

        _laneWalkers = new List<PedestrianWalker>[_network.lanes.Count];
        for (int i = 0; i < _laneWalkers.Length; i++) _laneWalkers[i] = new List<PedestrianWalker>();
        BuildSlots();

        // Pooled people sit under an inactive root so they never run or render until placed.
        _poolRoot = new GameObject("PedestrianPool").transform;
        _poolRoot.SetParent(transform, false);
        _poolRoot.gameObject.SetActive(false);
        _activeRoot = new GameObject("Pedestrians").transform;
        _activeRoot.SetParent(transform, false);

        if (player == null)
        {
            foreach (var cc in FindObjectsOfType<CharacterController>())
                if (cc.CompareTag("Player")) { player = cc.transform; break; }
        }
    }

    private void OnDisable()
    {
        if (_panicNavMeshInstance.valid) _panicNavMeshInstance.Remove();
    }

    private void Update()
    {
        Camera cam = Cam;
        if (cam == null || peoplePrefabs.Length == 0 || _network.lanes.Count == 0) return;

        _retargetTimer -= Time.deltaTime;
        if (_retargetTimer <= 0f)
        {
            _retargetTimer = 0.5f;
            if (matchCarDensity && viewRadius != null)
            {
                _targetActive = Mathf.Min(amount, Mathf.RoundToInt(viewRadius.CountCarsWithin(Center, spawnRadius) * peoplePerCar));
                _targetInView = Mathf.RoundToInt(viewRadius.CountCarsWithin(cam.transform.position, VisibleRadius) * peoplePerCar);
            }
            _peopleInView = CountPeopleWithin(cam.transform.position, VisibleRadius);
            CollectSlots(_slotsInDisc, Center, spawnRadius);
            CollectSlots(_slotsInView, cam.transform.position, VisibleRadius);
        }

        ReleaseParked();
        CreatePooled();
        SpawnPooled(cam);
        if (panicWhenPlayerNear && player != null) TriggerPanic(player.position, panicTriggerRadius);
        UpdateStanding(Time.deltaTime);
        KeepApart();
        KeepCirclesClear();
        MoveWalkers(Time.deltaTime);
        SeparateOverlaps();
        CheckActive(cam);
        UpdatePanicNavMesh();
    }

    // ---------- Keep-clear circles ----------
    // A scripted scene (a mission contact briefing the player) keeps the crowd off a circle around it: walkers about to step
    // into it turn back along the footpath's other edge, nobody stops for a chat inside it, and a chat already going on there
    // breaks up. Several can be active at once; each caller removes its own.
    private struct KeepClearCircle
    {
        public int id;
        public Vector3 center;
        public float radius;
    }

    private static readonly List<KeepClearCircle> _keepClear = new List<KeepClearCircle>();
    private static int _keepClearIds;
    const float KeepClearLookAhead = 2.5f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetKeepClear()
    {
        _keepClear.Clear();
        _keepClearIds = 0;
    }

    /// <summary>Keeps walkers out of a circle until <see cref="RemoveKeepClear"/>. Returns its id.</summary>
    public static int AddKeepClear(Vector3 center, float radius)
    {
        int id = ++_keepClearIds;
        _keepClear.Add(new KeepClearCircle { id = id, center = center, radius = radius });
        return id;
    }

    public static void MoveKeepClear(int id, Vector3 center, float radius)
    {
        for (int i = 0; i < _keepClear.Count; i++)
            if (_keepClear[i].id == id) _keepClear[i] = new KeepClearCircle { id = id, center = center, radius = radius };
    }

    public static void RemoveKeepClear(int id)
    {
        for (int i = _keepClear.Count - 1; i >= 0; i--)
            if (_keepClear[i].id == id) _keepClear.RemoveAt(i);
    }

    public static bool InKeepClear(Vector3 point, float margin)
    {
        for (int i = 0; i < _keepClear.Count; i++)
        {
            Vector3 d = point - _keepClear[i].center;
            d.y = 0f;
            float r = _keepClear[i].radius + margin;
            if (d.sqrMagnitude < r * r) return true;
        }
        return false;
    }

    private void KeepCirclesClear()
    {
        if (_keepClear.Count == 0) return;
        for (int g = _groups.Count - 1; g >= 0; g--)
        {
            List<PedestrianWalker> members = _groups[g].members;
            for (int i = 0; i < members.Count; i++)
            {
                if (members[i] == null || !InKeepClear(members[i].transform.position, 0.5f)) continue;
                EndGroup(g);
                break;
            }
        }

        Camera cam = Cam;
        for (int i = 0; i < _active.Count; i++)
        {
            PedestrianWalker walker = _active[i];
            // Someone placed there by another system (on a bench, chatting at a spot): gets up and walks off.
            if (walker.IsHeld)
            {
                if (InKeepClear(walker.transform.position, 0.5f)) SendHeldAway(walker);
                continue;
            }
            if (walker.State != PedestrianWalker.Mode.Lane || walker.Rejoining || walker.WantsRecycle) continue;
            Vector3 position = walker.transform.position;
            FootpathLane lane = _network.lanes[walker.Lane];
            Vector3 forward;
            Vector3 ahead = _network.Evaluate(walker.Lane, Mathf.Min(walker.Distance + KeepClearLookAhead, lane.Length), out forward);
            for (int c = 0; c < _keepClear.Count; c++)
            {
                KeepClearCircle circle = _keepClear[c];
                Vector3 now = position - circle.center, next = ahead - circle.center;
                now.y = next.y = 0f;
                // Stepping into it, or further in: walking out of it is fine.
                if (next.sqrMagnitude >= circle.radius * circle.radius || next.sqrMagnitude >= now.sqrMagnitude) continue;
                if (!TryTurnBack(walker, circle))
                {
                    // No other edge to turn back on: wait at the rim, and go once out of sight.
                    walker.SpeedScale = 0f;
                    if (cam != null && IsHiddenFromCamera(cam, position)) walker.RequestRecycle();
                }
                break;
            }
        }
    }

    // Off its spot onto the nearest footpath point outside every circle (or out of sight, back to the pool).
    private void SendHeldAway(PedestrianWalker walker)
    {
        Vector3 position = walker.transform.position;
        CollectSlots(_slotsNear, position, 14f);
        float best = float.MaxValue;
        int bestLane = -1;
        float bestDistance = 0f;
        for (int i = 0; i < _slotsNear.Count; i++)
        {
            int slot = _slotsNear[i];
            Vector3 spot = _slotPosition[slot];
            float d = (spot - position).sqrMagnitude;
            if (d >= best || InKeepClear(spot, 1f) || !LaneHasRoom(_slotLane[slot], _slotDistance[slot], 1.2f)) continue;
            best = d;
            bestLane = _slotLane[slot];
            bestDistance = _slotDistance[slot];
        }
        if (bestLane < 0)
        {
            Camera cam = Cam;
            if (cam != null && IsHiddenFromCamera(cam, position)) ReleaseDown(walker);
            return;
        }
        walker.LeaveHold();
        walker.StandCooldownUntil = Time.time + Random.Range(standCooldownMin, standCooldownMax);
        walker.FinishStanding(bestLane, bestDistance);
        _laneWalkers[bestLane].Add(walker);
    }

    // Onto the nearest stretch of lane heading the other way and away from the circle (the footpath's other edge).
    private bool TryTurnBack(PedestrianWalker walker, KeepClearCircle circle)
    {
        Vector3 position = walker.transform.position;
        CollectSlots(_slotsNear, position, 8f);
        float best = float.MaxValue;
        int bestLane = -1;
        float bestDistance = 0f;
        for (int i = 0; i < _slotsNear.Count; i++)
        {
            int slot = _slotsNear[i];
            int lane = _slotLane[slot];
            Vector3 spot = _slotPosition[slot];
            if (lane == walker.Lane || InKeepClear(spot, 1f)) continue;
            Vector3 forward;
            _network.Evaluate(lane, _slotDistance[slot], out forward);
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) continue;
            forward.Normalize();
            Vector3 away = spot - circle.center;
            away.y = 0f;
            if (Vector3.Dot(forward, walker.Forward) > -0.5f || Vector3.Dot(forward, away) < 0f) continue;
            if (!LaneHasRoom(lane, _slotDistance[slot], 1.2f)) continue;
            float d = (spot - position).sqrMagnitude;
            if (d >= best) continue;
            best = d;
            bestLane = lane;
            bestDistance = _slotDistance[slot];
        }
        if (bestLane < 0) return false;
        _laneWalkers[walker.Lane].Remove(walker);
        walker.FinishStanding(bestLane, bestDistance);   // walks over to that lane and on along it
        _laneWalkers[bestLane].Add(walker);
        return true;
    }

    // Makes everyone within radius of the point leave their lanes and run from it (player proximity, crime scenes, etc).
    public void TriggerPanic(Vector3 point, float radius)
    {
        float radiusSqr = radius * radius;
        for (int i = 0; i < _active.Count; i++)
        {
            PedestrianWalker walker = _active[i];
            Vector3 d = walker.transform.position - point;
            d.y = 0f;
            if (d.sqrMagnitude > radiusSqr) continue;

            PedestrianWalker.Mode before = walker.State;
            if (!walker.StartPanic(point, Random.Range(panicDurationMin, panicDurationMax), Random.Range(runSpeedMin, runSpeedMax))) continue;
            if (before == PedestrianWalker.Mode.Lane) _laneWalkers[walker.Lane].Remove(walker);
        }
    }

    // Density from the graphics quality profiles. Lowering it takes effect as people leave out of sight.
    public void SetDensity(float newPeoplePerCar, int newMaxAmount)
    {
        peoplePerCar = Mathf.Max(0f, newPeoplePerCar);
        _maxAmount = Mathf.Max(0, newMaxAmount);
        amount = matchCarDensity && carSpawner != null
            ? Mathf.Min(_maxAmount, Mathf.CeilToInt(carSpawner.amount * peoplePerCar))
            : Mathf.Min(amount, _maxAmount);
        if (!matchCarDensity) _targetActive = _targetInView = amount;
    }

    // Only people this close to the camera cast shadows (graphics quality profiles; 0 = none).
    public void SetShadowDistance(float distance)
    {
        shadowDistance = Mathf.Max(0f, distance);
    }

    // Panics everyone within radius of the line from -> to (a bullet path), or only the one closest to from.
    public int TriggerPanicAlongLine(Vector3 from, Vector3 to, float radius, Vector3 threat, bool closestOnly)
    {
        Vector3 line = to - from;
        float length = line.magnitude;
        if (length < 0.01f) return 0;
        Vector3 dir = line / length;
        float radiusSqr = radius * radius;
        PedestrianWalker closest = null;
        float closestAlong = float.MaxValue;
        int count = 0;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            PedestrianWalker walker = _active[i];
            Vector3 body = walker.transform.position + Vector3.up * BodyCenterHeight;
            float along = Vector3.Dot(body - from, dir);
            if (along < 0f || along > length) continue;
            if ((body - (from + dir * along)).sqrMagnitude > radiusSqr) continue;
            if (closestOnly)
            {
                if (along < closestAlong) { closestAlong = along; closest = walker; }
            }
            else if (PanicWalker(walker, threat)) count++;
        }
        if (closest != null && PanicWalker(closest, threat)) count++;
        return count;
    }

    // First person (closest to from) whose body centre is within radius of the line from -> to, or null.
    public PedestrianWalker FindFirstAlongLine(Vector3 from, Vector3 to, float radius)
    {
        Vector3 line = to - from;
        float length = line.magnitude;
        if (length < 0.01f) return null;
        Vector3 dir = line / length;
        float radiusSqr = radius * radius;
        PedestrianWalker closest = null;
        float closestAlong = float.MaxValue;
        for (int i = 0; i < _active.Count; i++)
        {
            PedestrianWalker walker = _active[i];
            Vector3 body = walker.transform.position + Vector3.up * BodyCenterHeight;
            float along = Vector3.Dot(body - from, dir);
            if (along < 0f || along > length || along >= closestAlong) continue;
            if ((body - (from + dir * along)).sqrMagnitude > radiusSqr) continue;
            closestAlong = along;
            closest = walker;
        }
        return closest;
    }

    public bool TriggerPanicFor(PedestrianWalker walker, Vector3 threat)
    {
        return walker != null && PanicWalker(walker, threat);
    }

    private bool PanicWalker(PedestrianWalker walker, Vector3 threat)
    {
        PedestrianWalker.Mode before = walker.State;
        if (!walker.StartPanic(threat, Random.Range(panicDurationMin, panicDurationMax), Random.Range(runSpeedMin, runSpeedMax))) return false;
        if (before == PedestrianWalker.Mode.Lane) _laneWalkers[walker.Lane].Remove(walker);
        return true;
    }

    public bool EnsurePanicNavMesh()
    {
        if (panicNavMesh == null) return false;
        if (!_panicNavMeshInstance.valid) _panicNavMeshInstance = NavMesh.AddNavMeshData(panicNavMesh);
        _lastOffLaneTime = Time.time;
        return _panicNavMeshInstance.valid;
    }

    private void UpdatePanicNavMesh()
    {
        if (!_panicNavMeshInstance.valid) return;
        if (_offLaneCount > 0) _lastOffLaneTime = Time.time;
        else if (Time.time - _lastOffLaneTime > panicNavMeshUnloadDelay) _panicNavMeshInstance.Remove();
    }

    public void OnRejoinedLane(PedestrianWalker walker)
    {
        _laneWalkers[walker.Lane].Add(walker);
    }

    // Damage hooks (PedestrianDamageBridge): a walker that went down leaves its lane, comes back running, or goes back to the pool.
    public void OnWalkerDowned(PedestrianWalker walker, PedestrianWalker.Mode before)
    {
        if (before == PedestrianWalker.Mode.Lane) _laneWalkers[walker.Lane].Remove(walker);
    }

    public void RecoverWalker(PedestrianWalker walker, Vector3 threat)
    {
        walker.RecoverFromDown(threat, Random.Range(panicDurationMin, panicDurationMax), Random.Range(runSpeedMin, runSpeedMax));
    }

    public void ReleaseDown(PedestrianWalker walker)
    {
        int index = _active.IndexOf(walker);
        if (index < 0) return;
        _active[index] = _active[_active.Count - 1];
        _active.RemoveAt(_active.Count - 1);
        Despawn(walker);
    }

    // A person outside the lanes for a scripted scene (a carjacked driver): already Down, it joins the crowd when it recovers.
    public PedestrianWalker CreateScriptedPerson(GameObject prefab, Vector3 position, Quaternion rotation)
    {
        PedestrianWalker walker = CreatePerson(prefab);
        _created++;
        walker.transform.SetParent(_activeRoot, true);
        walker.transform.SetPositionAndRotation(position, rotation);
        walker.EnterDown();
        _active.Add(walker);
        return walker;
    }

    // For other systems that place people themselves (AmbientPopulationManager): a talking-capable person whose name contains
    // the given text, from the pool or off a lane out of the camera's sight. Give them back with ReleaseDown. Null if nobody fits.
    public PedestrianWalker TakeFromCrowd(string nameContains)
    {
        Camera cam = Cam;
        if (cam == null) return null;
        for (int i = _inactive.Count; i > 0; i--)
        {
            PedestrianWalker pooled = _inactive.Dequeue();
            if (pooled.CanTalk && pooled.name.Contains(nameContains))
            {
                pooled.transform.SetParent(_activeRoot, true);
                _active.Add(pooled);
                return pooled;
            }
            _inactive.Enqueue(pooled);
        }
        int count = _active.Count;
        int start = count > 0 ? Random.Range(0, count) : 0;
        for (int i = 0; i < count; i++)
        {
            PedestrianWalker walker = _active[(start + i) % count];
            if (walker.State != PedestrianWalker.Mode.Lane || walker.Rejoining || !walker.CanTalk || !walker.name.Contains(nameContains)) continue;
            if (!IsHiddenFromCamera(cam, walker.transform.position)) continue;
            _laneWalkers[walker.Lane].Remove(walker);
            return walker;
        }
        return null;
    }

    public bool TrySampleOpenNavPoint(Vector3 around, float maxDistance, out Vector3 point)
    {
        NavMeshHit hit;
        point = around;
        if (!NavMesh.SamplePosition(around, out hit, maxDistance, NavMesh.AllAreas)) return false;
        point = hit.position;
        // A few hollow building shells still have walkable floors; never run into anything with a roof overhead.
        RaycastHit roof;
        return !(Physics.Raycast(point + Vector3.up * 120f, Vector3.down, out roof, 118f, ~0, QueryTriggerInteraction.Ignore)
                 && roof.point.y > point.y + 2.5f && roof.collider.GetComponentInParent<PedestrianWalker>() == null);
    }

    public bool TryFindNearestLanePoint(Vector3 from, NavMeshAgent agent, out int lane, out float distance, out Vector3 point)
    {
        lane = -1;
        distance = 0f;
        point = from;

        var candidates = new List<int>();
        for (float radius = 40f; radius <= 160f && candidates.Count == 0; radius *= 2f)
            CollectSlots(candidates, from, radius);
        candidates.Sort((a, b) => (_slotPosition[a] - from).sqrMagnitude.CompareTo((_slotPosition[b] - from).sqrMagnitude));

        var path = new NavMeshPath();
        int tried = 0;
        for (int i = 0; i < candidates.Count && tried < 8; i++)
        {
            int slot = candidates[i];
            if (!LaneHasRoom(_slotLane[slot], _slotDistance[slot])) continue;
            NavMeshHit hit;
            if (!NavMesh.SamplePosition(_slotPosition[slot], out hit, 1f, NavMesh.AllAreas)) continue;
            tried++;
            if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            lane = _slotLane[slot];
            distance = _slotDistance[slot];
            point = hit.position;
            return true;
        }
        return false;
    }

    private void BuildSlots()
    {
        var lanes = new List<int>();
        var distances = new List<float>();
        var positions = new List<Vector3>();
        for (int l = 0; l < _network.lanes.Count; l++)
        {
            FootpathLane lane = _network.lanes[l];
            for (float d = 0f; d < lane.Length - 1f; d += SlotSpacing)
            {
                Vector3 forward;
                Vector3 p = _network.Evaluate(l, d, out forward);
                int index = positions.Count;
                lanes.Add(l);
                distances.Add(d);
                positions.Add(p);
                Vector2Int cell = CellOf(p);
                List<int> list;
                if (!_slotCells.TryGetValue(cell, out list)) _slotCells[cell] = list = new List<int>();
                list.Add(index);
            }
        }
        _slotLane = lanes.ToArray();
        _slotDistance = distances.ToArray();
        _slotPosition = positions.ToArray();
    }

    private static Vector2Int CellOf(Vector3 p)
    {
        return new Vector2Int(Mathf.FloorToInt(p.x / SlotCellSize), Mathf.FloorToInt(p.z / SlotCellSize));
    }

    private void CollectSlots(List<int> into, Vector3 center, float radius)
    {
        into.Clear();
        float radiusSqr = radius * radius;
        Vector2Int min = CellOf(center - new Vector3(radius, 0f, radius));
        Vector2Int max = CellOf(center + new Vector3(radius, 0f, radius));
        for (int x = min.x; x <= max.x; x++)
        for (int z = min.y; z <= max.y; z++)
        {
            List<int> list;
            if (!_slotCells.TryGetValue(new Vector2Int(x, z), out list)) continue;
            for (int i = 0; i < list.Count; i++)
            {
                Vector3 d = _slotPosition[list[i]] - center;
                d.y = 0f;
                if (d.sqrMagnitude <= radiusSqr) into.Add(list[i]);
            }
        }
    }

    private void CreatePooled()
    {
        for (int i = 0; i < instantiatePerFrame && _created < amount && _active.Count + _inactive.Count + _parked.Count < _targetActive; i++, _created++)
        {
            GameObject prefab = peoplePrefabs[Random.Range(0, peoplePrefabs.Length)];
            _inactive.Enqueue(CreatePerson(prefab));
        }
    }

    private PedestrianWalker CreatePerson(GameObject prefab)
    {
        GameObject go = Instantiate(prefab, _poolRoot);

        var capsule = go.AddComponent<CapsuleCollider>();
        capsule.height = 1.8f;
        capsule.radius = 0.3f;
        capsule.center = new Vector3(0f, 0.9f, 0f);
        var body = go.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        var agent = go.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f;
        agent.height = 1.8f;
        agent.stoppingDistance = 0.2f;
        agent.autoBraking = false;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        agent.avoidancePriority = Random.Range(30, 70);

        var walker = go.AddComponent<PedestrianWalker>();
        walker.Setup(_network, this, agent);
        return walker;
    }

    private void SpawnPooled(Camera cam)
    {
        Vector3 camPos = cam.transform.position;
        for (int attempt = 0; attempt < spawnAttemptsPerFrame && _inactive.Count > 0; attempt++)
        {
            // People inside the view radius match the cars there; the rest of the disc matches the remaining cars.
            bool needInside = _peopleInView < _targetInView && _slotsInView.Count > 0;
            bool needOutside = _active.Count - _peopleInView < OutsideTarget && _slotsInDisc.Count > 0;
            if (!needInside && !needOutside) break;

            bool pickInside = needInside && (!needOutside || Random.value < 0.5f);
            List<int> source = pickInside ? _slotsInView : _slotsInDisc;
            int slot = source[Random.Range(0, source.Count)];
            Vector3 point = _slotPosition[slot];

            if (!IsHiddenFromCamera(cam, point)) continue;
            bool insideView = (point - camPos).sqrMagnitude <= VisibleRadius * VisibleRadius;
            if (insideView ? !needInside : !needOutside) continue;
            if (!LaneHasRoom(_slotLane[slot], _slotDistance[slot])) continue;

            PedestrianWalker walker = _inactive.Dequeue();
            walker.transform.SetParent(_activeRoot, true);
            walker.Place(_slotLane[slot], _slotDistance[slot], Random.Range(walkSpeedMin, walkSpeedMax));
            walker.SetVisible(insideView);
            _laneWalkers[walker.Lane].Add(walker);
            _active.Add(walker);
            if (insideView) _peopleInView++;
        }
    }

    private bool LaneHasRoom(int lane, float distance)
    {
        return LaneHasRoom(lane, distance, MinSpawnGap);
    }

    private bool LaneHasRoom(int lane, float distance, float gap)
    {
        List<PedestrianWalker> list = _laneWalkers[lane];
        for (int i = 0; i < list.Count; i++)
            if (Mathf.Abs(list[i].Distance - distance) < gap) return false;
        return true;
    }

    private void MoveWalkers(float dt)
    {
        for (int l = 0; l < _laneWalkers.Length; l++)
        {
            List<PedestrianWalker> list = _laneWalkers[l];
            int count = list.Count;
            if (count == 0) continue;
            SortByDistance(list);
            FootpathLane lane = _network.lanes[l];
            for (int i = 0; i < count; i++)
            {
                float gap;
                if (i + 1 < count) gap = list[i + 1].Distance - list[i].Distance;
                else if (lane.loop && count > 1) gap = list[0].Distance + lane.Length - list[i].Distance;
                else gap = float.MaxValue;
                list[i].GapAhead = gap;
            }
        }

        Vector3 playerPos = player != null ? player.position : Cam.transform.position;
        _offLaneCount = 0;
        for (int i = 0; i < _active.Count; i++)
        {
            PedestrianWalker walker = _active[i];
            if (walker.State == PedestrianWalker.Mode.Standing)
            {
                walker.TickStanding(dt);
                continue;
            }
            if (walker.State != PedestrianWalker.Mode.Lane)
            {
                _offLaneCount++;
                walker.TickOffLane(dt, playerPos, calmDistance);
                continue;
            }
            int previousLane = walker.Advance(dt);
            if (previousLane != walker.Lane)
            {
                _laneWalkers[previousLane].Remove(walker);
                _laneWalkers[walker.Lane].Add(walker);
            }
        }
    }

    // Walkers only queue behind others on their own lane, so this looks at everyone nearby: a person in the way
    // is passed by stepping aside, and when there is no room to step, by slowing until they have gone by.
    // Everyone's position, read once per pass: the pair loops below would otherwise read transform.position n² times a frame.
    private Vector3[] _positions = new Vector3[0];

    private void CachePositions()
    {
        int count = _active.Count;
        if (_positions.Length < count) _positions = new Vector3[Mathf.NextPowerOfTwo(count)];
        for (int i = 0; i < count; i++) _positions[i] = _active[i].transform.position;
    }

    private void KeepApart()
    {
        CachePositions();
        for (int i = 0; i < _active.Count; i++)
        {
            PedestrianWalker walker = _active[i];
            if (walker.State != PedestrianWalker.Mode.Lane) continue;

            Vector3 position = _positions[i];
            Vector3 forward = walker.Forward;
            Vector3 left = new Vector3(-forward.z, 0f, forward.x);
            float step = 0f;
            float scale = 1f;

            for (int j = 0; j < _active.Count; j++)
            {
                if (j == i) continue;
                Vector3 toOther = _positions[j] - position;
                toOther.y = 0f;
                float distanceSqr = toOther.sqrMagnitude;
                if (distanceSqr > AvoidRange * AvoidRange || distanceSqr < 1e-6f) continue;
                PedestrianWalker other = _active[j];
                float distance = Mathf.Sqrt(distanceSqr);

                float ahead = Vector3.Dot(toOther, forward);
                if (ahead < 0.1f) continue;
                float side = Vector3.Dot(toOther, left);
                if (Mathf.Abs(side) >= ClearWidth) continue;
                // Someone moving ahead at the same pace or faster isn't getting any closer.
                float closing = Vector3.Dot(forward * walker.Velocity.magnitude - other.Velocity, toOther / distance);
                if (closing <= 0.02f && distance > ComfortDistance) continue;

                // Passing someone coming the other way, both keep to their own right; otherwise step away from them.
                bool headOn = Vector3.Dot(forward, other.Forward) < -0.5f && other.State == PedestrianWalker.Mode.Lane;
                float direction = headOn || Mathf.Abs(side) < 0.05f ? -1f : -Mathf.Sign(side);
                float want = (ClearWidth - Mathf.Abs(side)) * direction;
                if (Mathf.Abs(want) > Mathf.Abs(step)) step = want;

                float slow = Mathf.Clamp01((distance - MinSeparation) / (ComfortDistance - MinSeparation));
                // At a crossing only one of the two gives way, or both would stop for good.
                bool yields = headOn || other.State != PedestrianWalker.Mode.Lane || walker.GetInstanceID() < other.GetInstanceID();
                if (yields && slow < scale) scale = slow;
            }

            walker.SpeedScale = scale;
            if (step == 0f)
            {
                walker.LateralTarget = Mathf.MoveTowards(walker.LateralTarget, 0f, Time.deltaTime * 0.5f);
                continue;
            }

            float target = Mathf.Clamp(walker.Lateral + step, -MaxLateral, MaxLateral);
            if (!RoomAt(position + left * (target - walker.Lateral)))
            {
                float opposite = Mathf.Clamp(walker.Lateral - step, -MaxLateral, MaxLateral);
                if (RoomAt(position + left * (opposite - walker.Lateral))) target = opposite;
                else
                {
                    target = walker.Lateral;
                    walker.SpeedScale = Mathf.Min(walker.SpeedScale, 0.4f);
                }
            }
            walker.LateralTarget = target;
        }
    }

    private bool RoomAt(Vector3 feet)
    {
        int hits = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.6f, feet + Vector3.up * 1.5f, 0.28f, _overlap, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits; i++)
        {
            Collider c = _overlap[i];
            if (c.GetComponentInParent<PedestrianWalker>() == null && c.attachedRigidbody == null) return false;
        }
        return true;
    }

    // Last line of defence: whatever the steering above missed, two people never stand inside each other.
    private void SeparateOverlaps()
    {
        CachePositions();
        for (int i = 0; i < _active.Count; i++)
        {
            PedestrianWalker a = _active[i];
            if (a.State == PedestrianWalker.Mode.Fleeing || a.State == PedestrianWalker.Mode.Returning) continue;
            for (int j = i + 1; j < _active.Count; j++)
            {
                Vector3 apart = _positions[j] - _positions[i];
                apart.y = 0f;
                float distanceSqr = apart.sqrMagnitude;
                if (distanceSqr >= MinSeparation * MinSeparation) continue;
                PedestrianWalker b = _active[j];
                if (b.State == PedestrianWalker.Mode.Fleeing || b.State == PedestrianWalker.Mode.Returning) continue;
                float distance = Mathf.Sqrt(distanceSqr);
                Vector3 direction = distance > 1e-3f ? apart / distance : a.transform.right;
                float overlap = MinSeparation - distance;
                bool aStands = a.State == PedestrianWalker.Mode.Standing && a.ArrivedAtSpot;
                bool bStands = b.State == PedestrianWalker.Mode.Standing && b.ArrivedAtSpot;
                if (aStands && bStands) continue;
                if (aStands) NudgeCached(j, direction * overlap);
                else if (bStands) NudgeCached(i, -direction * overlap);
                else
                {
                    NudgeCached(i, -direction * overlap * 0.5f);
                    NudgeCached(j, direction * overlap * 0.5f);
                }
            }
        }
    }

    private void NudgeCached(int index, Vector3 push)
    {
        PedestrianWalker walker = _active[index];
        if (walker.State == PedestrianWalker.Mode.Down) return;
        walker.Nudge(push);
        _positions[index] += push;
    }

    // A few people at a time stop to talk with whoever is beside them, or just wait a moment, then walk on.
    private sealed class StandingGroup
    {
        public readonly List<PedestrianWalker> members = new List<PedestrianWalker>();
        public float endsAt;
        public float nextLineAt;
        public float mustArriveBy;
        public bool chatting;
        public PedestrianWalker speaker;
    }

    private void UpdateStanding(float dt)
    {
        for (int g = _groups.Count - 1; g >= 0; g--)
        {
            StandingGroup group = _groups[g];
            group.members.RemoveAll(m => m == null || m.State != PedestrianWalker.Mode.Standing || !m.gameObject.activeInHierarchy);
            if (group.members.Count == 0 || (group.chatting && group.members.Count == 1 && group.speaker != group.members[0]))
            {
                EndGroup(g);
                continue;
            }

            bool arrived = true;
            for (int i = 0; i < group.members.Count; i++) arrived &= group.members[i].ArrivedAtSpot;
            if (arrived && Time.time >= group.nextLineAt) NextLine(group);
            if (Time.time >= group.endsAt || (!arrived && Time.time >= group.mustArriveBy)) EndGroup(g);
        }

        _groupTimer -= dt;
        if (_groupTimer > 0f || _active.Count < 2) return;
        _groupTimer = GroupCheckSeconds;

        int wantGroups = Mathf.FloorToInt(_active.Count * talkingShare / 2.5f);
        int wantWaiting = Mathf.FloorToInt(_active.Count * waitingShare);
        int groups = 0, waiting = 0;
        for (int g = 0; g < _groups.Count; g++)
        {
            if (_groups[g].chatting) groups++;
            else waiting++;
        }
        if (groups < wantGroups) TryStartConversation();
        if (waiting < wantWaiting) TryStartWaiting();
    }

    private void NextLine(StandingGroup group)
    {
        group.nextLineAt = Time.time + Random.Range(3f, 7f);
        if (!group.chatting)
        {
            PedestrianWalker alone = group.members[0];
            alone.PlayStand(alone.HasSecondIdle && Random.value < 0.5f ? "idle2" : "idle1");
            return;
        }

        // Taking turns: one talks, the others listen.
        PedestrianWalker next = group.members[Random.Range(0, group.members.Count)];
        if (next == group.speaker && group.members.Count > 1)
            next = group.members[(group.members.IndexOf(next) + 1) % group.members.Count];
        group.speaker = next;
        for (int i = 0; i < group.members.Count; i++)
        {
            PedestrianWalker member = group.members[i];
            member.PlayStand(member == next ? (Random.value < 0.5f ? "talk1" : "talk2") : "listen");
        }
    }

    private void EndGroup(int index)
    {
        StandingGroup group = _groups[index];
        _groups.RemoveAt(index);
        for (int i = 0; i < group.members.Count; i++)
        {
            PedestrianWalker member = group.members[i];
            member.StandCooldownUntil = Time.time + Random.Range(standCooldownMin, standCooldownMax);
            int lane = member.Lane;
            float distance = member.Distance;
            NearestLanePoint(member.transform.position, ref lane, ref distance);
            member.FinishStanding(lane, distance);
            _laneWalkers[member.Lane].Add(member);
        }
    }

    private void NearestLanePoint(Vector3 from, ref int lane, ref float distance)
    {
        CollectSlots(_slotsNear, from, 8f);
        float best = float.MaxValue;
        for (int i = 0; i < _slotsNear.Count; i++)
        {
            int slot = _slotsNear[i];
            float d = (_slotPosition[slot] - from).sqrMagnitude;
            if (d >= best || !LaneHasRoom(_slotLane[slot], _slotDistance[slot], 1.5f)) continue;
            best = d;
            lane = _slotLane[slot];
            distance = _slotDistance[slot];
        }
    }

    private bool FreeToStand(PedestrianWalker walker)
    {
        return walker.State == PedestrianWalker.Mode.Lane && !walker.Rejoining && Time.time >= walker.StandCooldownUntil;
    }

    private bool TryPlaceSpot(Vector3 around, out Vector3 spot)
    {
        spot = around;
        RaycastHit ground;
        if (!Physics.Raycast(around + Vector3.up * 1.2f, Vector3.down, out ground, 2.4f, ~0, QueryTriggerInteraction.Ignore)) return false;
        spot = around;
        spot.y = around.y;
        if (Mathf.Abs(ground.point.y - around.y) > 0.5f) return false;
        if (InKeepClear(around, GroupClearance)) return false;
        spot.y = ground.point.y + 0.02f;
        if (!RoomAt(spot)) return false;
        // Not on top of someone else who is standing.
        for (int g = 0; g < _groups.Count; g++)
        {
            for (int i = 0; i < _groups[g].members.Count; i++)
            {
                Vector3 d = _groups[g].members[i].transform.position - spot;
                d.y = 0f;
                if (d.sqrMagnitude < GroupClearance * GroupClearance) return false;
            }
        }
        return true;
    }

    private void TryStartConversation()
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            PedestrianWalker first = _active[Random.Range(0, _active.Count)];
            if (!first.CanTalk || !FreeToStand(first)) continue;

            _partners.Clear();
            for (int i = 0; i < _active.Count && _partners.Count < 2; i++)
            {
                PedestrianWalker other = _active[i];
                if (other == first || !other.CanTalk || !FreeToStand(other)) continue;
                Vector3 d = other.transform.position - first.transform.position;
                if (Mathf.Abs(d.y) < 0.5f && d.sqrMagnitude < GroupGatherRange * GroupGatherRange) _partners.Add(other);
            }
            if (_partners.Count == 0) continue;
            if (_partners.Count == 2 && Random.value > 0.3f) _partners.RemoveAt(1);

            Vector3 centre = first.transform.position;
            for (int i = 0; i < _partners.Count; i++) centre += _partners[i].transform.position;
            centre /= _partners.Count + 1;

            // Spread around the middle, with the pair roughly along the footpath so they don't block it.
            int size = _partners.Count + 1;
            float angle = Mathf.Atan2(first.Forward.x, first.Forward.z) * Mathf.Rad2Deg + Random.Range(-25f, 25f);
            float radius = size == 2 ? 0.55f : 0.75f;
            bool fits = true;
            for (int i = 0; i < size && fits; i++)
            {
                Vector3 around = centre + Quaternion.Euler(0f, angle + i * 360f / size, 0f) * Vector3.forward * radius;
                fits = TryPlaceSpot(around, out _spots[i]);
            }
            if (!fits) continue;

            var group = new StandingGroup { chatting = true };
            AddToGroup(group, first, _spots[0], centre);
            for (int i = 0; i < _partners.Count; i++) AddToGroup(group, _partners[i], _spots[i + 1], centre);
            group.endsAt = Time.time + Random.Range(talkSecondsMin, talkSecondsMax);
            group.mustArriveBy = Time.time + ArriveTimeout;
            group.nextLineAt = Time.time;
            _groups.Add(group);
            return;
        }
    }

    private void TryStartWaiting()
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            PedestrianWalker walker = _active[Random.Range(0, _active.Count)];
            if (!FreeToStand(walker)) continue;

            // Off to one side of the lane, so others have room to go by.
            Vector3 left = new Vector3(-walker.Forward.z, 0f, walker.Forward.x);
            float side = Random.value < 0.5f ? -1f : 1f;
            Vector3 ahead = walker.transform.position + walker.Forward * 1.2f;
            Vector3 spot;
            if (!TryPlaceSpot(ahead + left * side * 0.8f, out spot) && !TryPlaceSpot(ahead - left * side * 0.8f, out spot)) continue;

            var group = new StandingGroup { chatting = false };
            AddToGroup(group, walker, spot, spot + (Random.value < 0.5f ? left : -left) * 3f);
            group.endsAt = Time.time + Random.Range(waitSecondsMin, waitSecondsMax);
            group.mustArriveBy = Time.time + ArriveTimeout;
            group.nextLineAt = Time.time;
            _groups.Add(group);
            return;
        }
    }

    private void AddToGroup(StandingGroup group, PedestrianWalker walker, Vector3 spot, Vector3 faceToward)
    {
        _laneWalkers[walker.Lane].Remove(walker);
        walker.BeginStanding(spot, faceToward);
        group.members.Add(walker);
    }

    private static void SortByDistance(List<PedestrianWalker> list)
    {
        for (int i = 1; i < list.Count; i++)
        {
            PedestrianWalker item = list[i];
            int j = i - 1;
            while (j >= 0 && list[j].Distance > item.Distance)
            {
                list[j + 1] = list[j];
                j--;
            }
            list[j + 1] = item;
        }
    }

    private void CheckActive(Camera cam)
    {
        if (_active.Count == 0) return;

        Vector3 center = Center;
        Vector3 camPos = cam.transform.position;
        float despawnSqr = (spawnRadius + 15f) * (spawnRadius + 15f);
        float showSqr = VisibleRadius * VisibleRadius;
        float hide = VisibleRadius + HideMargin;
        float hideSqr = hide * hide;

        int count = Mathf.Min(peopleCheckedPerFrame, _active.Count);
        for (int i = 0; i < count; i++)
        {
            if (_cursor >= _active.Count) _cursor = 0;
            PedestrianWalker walker = _active[_cursor];

            Vector3 pos = walker.transform.position;
            Vector3 fromCenter = pos - center;
            fromCenter.y = 0f;
            bool outsideDisc = fromCenter.sqrMagnitude > despawnSqr;
            float distSqr = (pos - camPos).sqrMagnitude;
            bool insideView = distSqr <= showSqr;
            // Surplus people (car count dropped) are only removed where the camera can't see them vanish.
            bool surplus = insideView
                ? _peopleInView > _targetInView + 3
                : _active.Count - _peopleInView > OutsideTarget + 5;
            bool removableUnseen = (walker.WantsRecycle || surplus) && IsHiddenFromCamera(cam, pos);

            if (outsideDisc || removableUnseen)
            {
                if (insideView) _peopleInView--;
                Despawn(walker);
                _active[_cursor] = _active[_active.Count - 1];
                _active.RemoveAt(_active.Count - 1);
                continue;
            }

            bool visible = walker.IsVisible;
            if (visible && distSqr >= hideSqr) walker.SetVisible(false);
            else if (!visible && distSqr <= showSqr) walker.SetVisible(true);
            walker.SetCastShadows(distSqr <= shadowDistance * shadowDistance);
            _cursor++;
        }
    }

    private void Despawn(PedestrianWalker walker)
    {
        // Their group carries on without them; they were already off the lane lists.
        if (walker.State == PedestrianWalker.Mode.Standing) walker.OnDespawned();

        if (walker.State == PedestrianWalker.Mode.Lane)
        {
            _laneWalkers[walker.Lane].Remove(walker);
            walker.OnDespawned();
            walker.transform.SetParent(_poolRoot, true);
            _inactive.Enqueue(walker);
            return;
        }

        // A car's player sensor keeps braking for a collider that is deactivated in place, so move the
        // runner out of range first and only pool it once physics has seen it leave.
        walker.OnDespawned();
        walker.transform.position = ParkingSpot;
        _parked.Add(walker);
        _parkedAtFixedTime.Add(Time.fixedTime);
    }

    private static readonly Vector3 ParkingSpot = new Vector3(0f, -2000f, 0f);
    private readonly List<PedestrianWalker> _parked = new List<PedestrianWalker>();
    private readonly List<float> _parkedAtFixedTime = new List<float>();

    private void ReleaseParked()
    {
        for (int i = _parked.Count - 1; i >= 0; i--)
        {
            if (Time.fixedTime <= _parkedAtFixedTime[i] + Time.fixedDeltaTime) continue;
            _parked[i].transform.SetParent(_poolRoot, true);
            _inactive.Enqueue(_parked[i]);
            _parked.RemoveAt(i);
            _parkedAtFixedTime.RemoveAt(i);
        }
    }

    private int CountPeopleWithin(Vector3 point, float radius)
    {
        float radiusSqr = radius * radius;
        int count = 0;
        for (int i = 0; i < _active.Count; i++)
            if ((_active[i].transform.position - point).sqrMagnitude <= radiusSqr) count++;
        return count;
    }

    [Tooltip("Extra places nobody may be spawned near (e.g. a called taxi), using minSpawnDistanceFromCamera.")]
    public List<Transform> noSpawnAround = new List<Transform>();

    private bool IsHiddenFromCamera(Camera cam, Vector3 point)
    {
        Vector3 camPos = cam.transform.position;
        float dist = Vector3.Distance(point, camPos);
        if (dist < minSpawnDistanceFromCamera) return false;
        for (int i = 0; i < noSpawnAround.Count; i++)
            if (noSpawnAround[i] != null && (noSpawnAround[i].position - point).sqrMagnitude < minSpawnDistanceFromCamera * minSpawnDistanceFromCamera)
                return false;
        if (dist > VisibleRadius + HideMargin) return true;

        Vector3 vp = cam.WorldToViewportPoint(point + Vector3.up);
        bool onScreen = vp.z > 0f
            && vp.x > -viewportMargin && vp.x < 1f + viewportMargin
            && vp.y > -viewportMargin && vp.y < 1f + viewportMargin;
        return !onScreen;
    }
}
