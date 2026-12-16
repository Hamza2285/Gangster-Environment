using System.Collections;
using OpenworldCrime.Player;
using OpenworldCrime.Vehicles;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Somebody who rides along in the passenger seat: opens the door, gets in, pulls it shut, sits, and gets out again the same way.
// The clips are the player's own get-in / get-out clips mirrored to the other side of the car; the body is guided from beside
// the door onto the seat (and back) while they play. Sits on the passenger's puppet (an Animator with a humanoid avatar).
public class CarPassenger : MonoBehaviour
{
    // Clip times (share of the clip), as the player's: PlayerVehicleInteraction.
    const float InStart = 0.16f, InEnd = 0.95f, InMoveFrom = 0.3f, InMoveTo = 0.8f, InDoorOpen = 0.19f, InDoorShut = 0.72f;
    const float OutEnd = 0.95f, OutRiseFrom = 0.34f, OutRiseTo = 0.48f, OutMoveTo = 0.92f, OutDoorOpen = 0.1f, OutDoorShut = 0.85f;
    const float InSpeed = 1.9f, OutSpeed = 1.6f;
    static readonly Vector3 SeatOffset = new Vector3(0f, -0.06f, 0.13f);   // where the get-in clip ends, from the seat

    const int GetInClip = 0, SitClip = 1, GetOutClip = 2;
    readonly AnimationClip[] clips = new AnimationClip[3];

    Animator animator;
    PlayerVehicleInteraction driver;
    IVehicleController vehicle;
    PlayableGraph graph;
    AnimationPlayableOutput output;
    AnimationMixerPlayable mixer;
    readonly AnimationClipPlayable[] plays = new AnimationClipPlayable[3];
    float seated;             // how far the riding pose is held (0..1)
    Vector3 seatHips;

    /// <summary>Ends the get-in or get-out that is playing at once (in the seat, or beside the car).</summary>
    public bool Skip { get; set; }
    public bool Aboard { get; private set; }

    public void Setup(PlayerVehicleInteraction jason, AnimationClip getIn, AnimationClip sit, AnimationClip getOut)
    {
        animator = GetComponent<Animator>();
        driver = jason;
        clips[GetInClip] = getIn;
        clips[SitClip] = sit;
        clips[GetOutClip] = getOut;
        // Read now, far from the player: playing them through shows for a frame.
        Measure(getIn);
        Measure(getOut);
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }

    // ---------- The car ----------

    Transform Car => (vehicle as Component) != null ? (vehicle as Component).transform : null;

    static VehicleDoor Door(IVehicleController car) => car is IVehiclePassengerSide side ? side.GetPassengerDoor() : null;

    /// <summary>Where a passenger stands at the door, facing the car (on the ground). Out: the direction away from the car.</summary>
    public static Vector3 DoorSpot(IVehicleController car, out Vector3 outward)
    {
        Transform body = (car as Component).transform;
        Transform point = car is IVehiclePassengerSide side ? side.GetPassengerEnterPoint() : null;
        Vector3 at = point != null ? point.position : VehiclePassengerSide.MirrorPoint(body, car.GetEnterPoint().position);
        outward = body.right * (body.InverseTransformPoint(at).x >= 0f ? 1f : -1f);
        outward.y = 0f;
        outward.Normalize();
        return OnGround(at);
    }

    static Vector3 OnGround(Vector3 p)
    {
        int mask = ~(1 << 2 | 1 << LayerMask.NameToLayer("Player") | 1 << LayerMask.NameToLayer("Vehicle"));
        return Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 4f, mask, QueryTriggerInteraction.Ignore) ? hit.point : p;
    }

    // The passenger seat: the driver's, mirrored.
    void SeatPose(Vector3 offset, out Vector3 position, out Quaternion rotation)
    {
        Transform car = Car, seat = vehicle.GetDriverSeat();
        position = VehiclePassengerSide.MirrorPoint(car, seat.TransformPoint(offset));
        rotation = Mirrored(car, seat);
    }

    static Quaternion Mirrored(Transform car, Transform t)
    {
        Vector3 forward = car.InverseTransformDirection(t.forward), up = car.InverseTransformDirection(t.up);
        forward.x = -forward.x;
        up.x = -up.x;
        return Quaternion.LookRotation(car.TransformDirection(forward), car.TransformDirection(up));
    }

    // ---------- Getting in ----------

    /// <summary>Gets in, or (at once) simply sits there with the door shut.</summary>
    public IEnumerator GetInOrSit(IVehicleController car, bool atOnce)
    {
        var routine = GetIn(car);
        while (true)
        {
            if (atOnce) Skip = true;
            if (!routine.MoveNext()) yield break;
            yield return routine.Current;
        }
    }

    public IEnumerator GetIn(IVehicleController car)
    {
        vehicle = car;
        var path = Measure(clips[GetInClip]);
        var door = Door(car);
        Vector3 from = DoorSpot(car, out Vector3 outward);
        Quaternion facing = Quaternion.LookRotation(-outward);
        Vector3 atPosition = transform.position;
        Quaternion atRotation = transform.rotation;
        SeatPose(SeatOffset, out Vector3 seat, out Quaternion seatRotation);
        BuildGraph();
        Show(GetInClip);

        bool opened = false, shut = false;
        float length = clips[GetInClip].length, n = InStart;
        path.At(n, out Vector3 p0, out Quaternion r0);
        Place(path, p0, r0, from, facing, InEnd, out Vector3 rawEnd, out Quaternion rawEndRotation);
        for (float t = 0f; n < InEnd && !Skip && Car != null; t += Time.deltaTime)
        {
            n = Mathf.Min(InEnd, InStart + t * InSpeed / length);
            plays[GetInClip].SetTime(n * length);
            output.SetWeight(Mathf.Clamp01(t / 0.2f));
            Place(path, p0, r0, from, facing, n, out Vector3 p, out Quaternion r);
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(InMoveFrom, InMoveTo, n));
            p += (seat - rawEnd) * k;
            r = Quaternion.Slerp(Quaternion.identity, seatRotation * Quaternion.Inverse(rawEndRotation), k) * r;
            float line = Mathf.SmoothStep(0f, 1f, t / 0.25f);   // the last half step onto the spot
            transform.SetPositionAndRotation(Vector3.Lerp(atPosition, p, line), Quaternion.Slerp(atRotation, r, line));
            if (!opened && n >= InDoorOpen) { opened = true; if (door != null) door.Open(0.45f); }
            if (opened && !shut && n >= InDoorShut && (door == null || !door.IsMoving)) { shut = true; if (door != null) door.Close(0.4f); }
            yield return null;
        }
        if (Car == null) yield break;

        // Settles into the riding pose.
        transform.SetParent(Car, true);
        Aboard = true;
        SeatPose(Vector3.zero, out seat, out seatRotation);
        seatHips = Car.InverseTransformPoint(seat) + Vector3.up * 0.55f;   // until the driver's hips are known
        output.SetWeight(1f);
        Quaternion settle = Quaternion.Inverse(Car.rotation) * transform.rotation, sit = Quaternion.Inverse(Car.rotation) * seatRotation;
        for (float t = 0f; t < 0.4f && !Skip; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / 0.4f);
            Blend(GetInClip, SitClip, k);
            seated = k;
            transform.localRotation = Quaternion.Slerp(settle, sit, k);
            yield return null;
        }
        Show(SitClip);
        seated = 1f;
        transform.localRotation = sit;
        // A skipped get-in leaves the door where it was.
        for (float t = 0f; door != null && door.IsMoving && t < 1f; t += Time.deltaTime) yield return null;
        if (door != null && door.IsOpen) door.Close(0.3f);
    }

    // ---------- Getting out ----------

    /// <summary>Out of the passenger door, left standing beside the car with the door shut.</summary>
    public IEnumerator GetOut()
    {
        if (!Aboard || Car == null) yield break;
        var path = Measure(clips[GetOutClip]);
        var door = Door(vehicle);
        Transform exit = vehicle.GetExitPoint() != null ? vehicle.GetExitPoint() : vehicle.GetEnterPoint();
        Vector3 to = OnGround(VehiclePassengerSide.MirrorPoint(Car, exit.position));
        Quaternion toRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(Mirrored(Car, exit) * Vector3.forward, Vector3.up));
        SeatPose(Vector3.zero, out Vector3 seat, out Quaternion seatRotation);
        Vector3 atPosition = transform.position;
        Quaternion atRotation = transform.rotation;
        transform.SetParent(null, true);
        Aboard = false;

        bool opened = false, shut = false;
        float length = clips[GetOutClip].length, n = 0f;
        path.At(0f, out Vector3 p0, out Quaternion r0);
        Place(path, p0, r0, seat, seatRotation, OutEnd, out Vector3 rawEnd, out Quaternion rawEndRotation);
        for (float t = 0f; n < OutEnd && !Skip && Car != null; t += Time.deltaTime)
        {
            n = Mathf.Min(OutEnd, t * OutSpeed / length);
            plays[GetOutClip].SetTime(n * length);
            float start = Mathf.SmoothStep(0f, 1f, t / 0.3f);
            Blend(SitClip, GetOutClip, start);
            seated = 0f;
            Place(path, p0, r0, seat, seatRotation, n, out Vector3 p, out Quaternion r);
            // Up while standing, then across onto the spot beside the car.
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(OutRiseTo, OutMoveTo, n));
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(OutRiseFrom, OutRiseTo, n));
            p += new Vector3((to.x - rawEnd.x) * k, (to.y - rawEnd.y) * rise, (to.z - rawEnd.z) * k);
            r = Quaternion.Slerp(Quaternion.identity, toRotation * Quaternion.Inverse(rawEndRotation), k) * r;
            transform.SetPositionAndRotation(Vector3.Lerp(atPosition, p, start), Quaternion.Slerp(atRotation, r, start));
            if (!opened && n >= OutDoorOpen) { opened = true; if (door != null) door.Open(0.45f); }
            if (opened && !shut && n >= OutDoorShut && (door == null || !door.IsMoving)) { shut = true; if (door != null) door.Close(0.4f); }
            yield return null;
        }
        transform.SetPositionAndRotation(to, toRotation);
        Vector3 up = transform.up;
        if (up.y < 0.999f) transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, Vector3.up));
        if (opened && !shut && door != null)
        {
            for (float t = 0f; door != null && door.IsMoving && t < 1f; t += Time.deltaTime) yield return null;
            if (door != null) door.Close(0.4f);
        }
        // Back to her own walking.
        for (float t = 0f; t < 0.25f && !Skip; t += Time.deltaTime) { output.SetWeight(1f - t / 0.25f); yield return null; }
        Release();
    }

    /// <summary>Out of the car at once (it is wrecked or gone).</summary>
    public void Leave()
    {
        transform.SetParent(null, true);
        Aboard = false;
        Release();
    }

    void Release()
    {
        seated = 0f;
        if (graph.IsValid()) graph.Destroy();
    }

    // ---------- Clips ----------

    void BuildGraph()
    {
        if (graph.IsValid()) graph.Destroy();
        graph = PlayableGraph.Create("Car passenger");
        output = AnimationPlayableOutput.Create(graph, "Body", animator);
        mixer = AnimationMixerPlayable.Create(graph, 3);
        for (int i = 0; i < 3; i++)
        {
            plays[i] = AnimationClipPlayable.Create(graph, clips[i]);
            plays[i].SetApplyFootIK(false);
            if (i != SitClip) plays[i].SetSpeed(0);   // their time is set by hand
            graph.Connect(plays[i], 0, mixer, i);
        }
        output.SetSourcePlayable(mixer);
        output.SetWeight(0f);
        graph.Play();
    }

    void Show(int clip) => Blend(clip, clip, 1f);

    void Blend(int from, int to, float k)
    {
        for (int i = 0; i < 3; i++) mixer.SetInputWeight(i, i == to ? k : i == from ? 1f - k : 0f);
    }

    // How the clip moves the body by itself, from its first frame.
    class RootPath
    {
        public Vector3[] positions;
        public Quaternion[] rotations;

        public void At(float n, out Vector3 position, out Quaternion rotation)
        {
            float f = Mathf.Clamp01(n) * (positions.Length - 1);
            int i = Mathf.Min((int)f, positions.Length - 2);
            position = Vector3.Lerp(positions[i], positions[i + 1], f - i);
            rotation = Quaternion.Slerp(rotations[i], rotations[i + 1], f - i);
        }
    }

    readonly System.Collections.Generic.Dictionary<AnimationClip, RootPath> measured = new System.Collections.Generic.Dictionary<AnimationClip, RootPath>();

    // Played through once on the spot, within the frame, to read it.
    RootPath Measure(AnimationClip clip)
    {
        if (measured.TryGetValue(clip, out RootPath path)) return path;
        const int steps = 80;
        path = new RootPath { positions = new Vector3[steps + 1], rotations = new Quaternion[steps + 1] };
        Transform parent = transform.parent;
        Vector3 position = transform.position;
        Quaternion rotation = transform.rotation;
        bool rootMotion = animator.applyRootMotion;
        transform.SetParent(null, true);
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        animator.applyRootMotion = true;
        var probe = PlayableGraph.Create("Root path");
        probe.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        var probeOutput = AnimationPlayableOutput.Create(probe, "Body", animator);
        probeOutput.SetSourcePlayable(AnimationClipPlayable.Create(probe, clip));
        probe.Play();
        probe.Evaluate(0f);
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        path.rotations[0] = Quaternion.identity;
        for (int i = 1; i <= steps; i++)
        {
            probe.Evaluate(clip.length / steps * 0.9999f);
            path.positions[i] = transform.position;
            path.rotations[i] = transform.rotation;
        }
        probe.Destroy();
        animator.applyRootMotion = rootMotion;
        transform.SetParent(parent, true);
        transform.SetPositionAndRotation(position, rotation);
        measured[clip] = path;
        return path;
    }

    // The clip's own motion at time n, started (at p0, r0 of its path) from a given pose.
    static void Place(RootPath path, Vector3 p0, Quaternion r0, Vector3 from, Quaternion facing, float n, out Vector3 position, out Quaternion rotation)
    {
        path.At(n, out Vector3 p, out Quaternion r);
        Quaternion turn = facing * Quaternion.Inverse(r0);
        position = from + turn * (p - p0);
        rotation = turn * r;
    }

    // ---------- Riding ----------

    // After the animation: hips where the driver's are, mirrored (the bench clip sits lower than a driver), legs in the footwell.
    void LateUpdate()
    {
        Transform car = Car;
        if (seated <= 0f || !Aboard || car == null || animator == null || !animator.isHuman) return;
        var driverAnimator = driver != null && driver.State == VehicleInteractionState.InVehicle ? driver.GetComponent<Animator>() : null;
        Transform dh = driverAnimator != null && driverAnimator.isHuman ? driverAnimator.GetBoneTransform(HumanBodyBones.Hips) : null;
        if (dh != null)
        {
            Vector3 d = car.InverseTransformPoint(dh.position);
            if (Mathf.Abs(d.x) > 0.1f) seatHips = new Vector3(-d.x, d.y, d.z);
        }
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (hips != null) transform.position += (car.TransformPoint(seatHips) - hips.position) * seated;
        for (int side = 0; side < 2; side++)
        {
            Transform thigh = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
            Transform shin = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
            Transform foot = animator.GetBoneTransform(side == 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            if (thigh == null || shin == null || foot == null) continue;
            Point(thigh, shin, car.TransformDirection(new Vector3(side == 0 ? -0.08f : 0.08f, 0.1f, 1f)), seated);
            Point(shin, foot, car.TransformDirection(new Vector3(0f, -0.62f, 0.78f)), seated);
        }
    }

    static void Point(Transform bone, Transform next, Vector3 direction, float weight) =>
        bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(next.position - bone.position, direction), weight) * bone.rotation;
}
