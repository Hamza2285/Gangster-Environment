using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenworldCrime.Vehicles
{
    /// <summary>
    /// Fake headlights for any car with <see cref="VehicleLights"/>: a faint light cone in front of each lamp, a soft light pool
    /// on the road and a glow on each lamp (one mesh, one shared material, one renderer; no real-time lights). Shown only
    /// while the car's headlights are on (<see cref="VehicleLights.HeadlightsChanged"/>, no polling of the lamp state).
    /// While lit, the camera distance is checked a few times a second: near cars (up to Max Beam Cars, cars on screen first)
    /// show beams + pool + glows, farther cars only the glows, the rest nothing; the shader fades each step so nothing pops.
    /// Lamp positions: Custom Lamps when set (the new-model builder writes them), otherwise placed from the car's headlight
    /// geometry. The mesh is built once per car model and shared by every copy (pooled traffic included).
    /// VehicleLights adds this component at runtime to cars that do not have it, so older prefabs need no edit.
    /// Broken headlights (<see cref="VehicleLights.LampsChanged"/>): the mesh of the lamps still whole is used (cached per model
    /// and lamp set, like the full one); with both broken the car shows nothing.
    /// The renderer is switched with its GameObject: TrafficViewRadius toggles every traffic renderer's enabled flag for
    /// its own show radius, and that keeps working on top of this.
    /// </summary>
    [DisallowMultipleComponent]
    public class VehicleHeadlightBeams : MonoBehaviour
    {
        private enum Mode { Off, Glow, Beams }

        [Tooltip("Empty = the shared Resources/HeadlightBeamSettings.")]
        [SerializeField] private HeadlightBeamSettings settings;
        [SerializeField] private VehicleLights lights;

        [Header("Custom Lamps (car local space)")]
        [Tooltip("Off = placed from the car's headlight geometry.")]
        [SerializeField] private bool useCustomLamps;
        [SerializeField] private Vector3 leftLamp = new Vector3(-0.7f, 0.65f, 2.2f);
        [SerializeField] private Vector3 rightLamp = new Vector3(0.7f, 0.65f, 2.2f);

        private struct ModelMeshes
        {
            public Mesh beams;
            public Mesh glow;
        }

        private static readonly Dictionary<string, ModelMeshes> meshCache = new Dictionary<string, ModelMeshes>();
        private static int beamCarCount;
        private static Camera cachedCamera;
        private static bool warnedMissingSettings;
        private static HeadlightBeamSettings appliedGlobals;

        private GameObject beamObject;
        private MeshFilter beamFilter;
        private ModelMeshes meshes;
        private Vector3 leftLampPosition;
        private Vector3 rightLampPosition;
        private VehicleLampCorner meshesBroken;
        private Renderer visibilityProbe;
        private Mode mode = Mode.Off;
        private Coroutine watchRoutine;

        /// <summary>Number of cars currently showing beams (debug / profiling).</summary>
        public static int BeamCarCount => beamCarCount;

        /// <summary>Headlight centres (car local space) once placed (after Awake). False while not placed.</summary>
        public bool TryGetLampCentres(out Vector3 left, out Vector3 right)
        {
            left = leftLampPosition;
            right = rightLampPosition;
            return beamObject != null;
        }

        /// <summary>Editor setup (new-model builder): explicit lamp centres in the car's local space.</summary>
        public void SetCustomLamps(Vector3 left, Vector3 right, HeadlightBeamSettings beamSettings, VehicleLights vehicleLights)
        {
            useCustomLamps = true;
            leftLamp = left;
            rightLamp = right;
            settings = beamSettings;
            lights = vehicleLights;
        }

        private void Awake()
        {
            if (lights == null) lights = GetComponent<VehicleLights>();
            if (settings == null) settings = Resources.Load<HeadlightBeamSettings>(HeadlightBeamSettings.ResourceName);
            if (lights == null || settings == null || settings.Material == null)
            {
                if (!warnedMissingSettings)
                {
                    warnedMissingSettings = true;
                    Debug.LogWarning($"[{nameof(VehicleHeadlightBeams)}] '{name}': no VehicleLights, or no HeadlightBeamSettings with a material " +
                                     $"(Resources/{HeadlightBeamSettings.ResourceName}). Fake headlights are off.", this);
                }
                enabled = false;
                return;
            }
            if (appliedGlobals != settings)
            {
                appliedGlobals = settings;
                settings.ApplyShaderGlobals();
            }

            if (useCustomLamps)
            {
                leftLampPosition = leftLamp;
                rightLampPosition = rightLamp;
            }
            else PlaceLamps(out leftLampPosition, out rightLampPosition);
            meshes = GetMeshes(VehicleLampCorner.None);
            beamObject = new GameObject("HeadlightBeams");
            beamObject.layer = gameObject.layer;
            beamObject.SetActive(false);
            // Not a child of the car: RCC_Camera's auto focus sizes the chase distance from every renderer under the car
            // (RCC_GetBounds), and the beams reach many metres ahead, which pushed the camera far back. LateUpdate follows the car.
            beamObject.hideFlags = HideFlags.DontSave;
            Follow();
            beamFilter = beamObject.AddComponent<MeshFilter>();
            beamFilter.sharedMesh = meshes.glow;
            var r = beamObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = settings.Material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            r.allowOcclusionWhenDynamic = false;

            for (int i = 0; i < lights.Slots.Count && visibilityProbe == null; i++) visibilityProbe = lights.Slots[i].renderer;

            if (settings.TuneRealtimeSpot)
                foreach (Light spot in lights.RealtimeHeadlights) settings.TuneSpot(spot);
        }

        private void OnEnable()
        {
            if (beamObject == null) return;
            lights.HeadlightsChanged += HandleHeadlightsChanged;
            lights.LampsChanged += HandleLampsChanged;
            HandleLampsChanged();
        }

        private void OnDisable()
        {
            if (lights != null)
            {
                lights.HeadlightsChanged -= HandleHeadlightsChanged;
                lights.LampsChanged -= HandleLampsChanged;
            }
            StopWatching();
            SetMode(Mode.Off);
        }

        private void OnDestroy()
        {
            if (beamObject != null) Destroy(beamObject);
        }

        private void LateUpdate()
        {
            if (mode != Mode.Off) Follow();
        }

        private void Follow()
        {
            Transform t = beamObject.transform;
            t.SetPositionAndRotation(transform.position, transform.rotation);
            t.localScale = transform.lossyScale;
        }

        // A broken headlight drops out of the mesh; with both broken the car shows nothing (as with its headlights off).
        private void HandleLampsChanged()
        {
            VehicleLampCorner broken = lights.BrokenLamps & VehicleLampCorner.Front;
            if (broken != meshesBroken)
            {
                meshesBroken = broken;
                if (broken != VehicleLampCorner.Front)
                {
                    meshes = GetMeshes(broken);
                    if (mode != Mode.Off) beamFilter.sharedMesh = mode == Mode.Beams ? meshes.beams : meshes.glow;
                }
            }
            HandleHeadlightsChanged(lights.HeadlightsOn);
        }

        private void HandleHeadlightsChanged(bool on)
        {
            // activeInHierarchy too: VehicleLights raises LampsChanged from its OnDisable while the car is being pooled, before
            // this component's own OnDisable (OnEnable re-applies everything).
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy) return;
            on &= lights.FrontLampIntact;
            if (on)
            {
                if (watchRoutine == null) watchRoutine = StartCoroutine(Watch());
            }
            else
            {
                StopWatching();
                SetMode(Mode.Off);
            }
        }

        private void StopWatching()
        {
            if (watchRoutine != null) StopCoroutine(watchRoutine);
            watchRoutine = null;
        }

        private IEnumerator Watch()
        {
            // Spread the checks of many cars over the interval.
            yield return new WaitForSeconds(Random.Range(0f, settings.CheckInterval));
            var wait = new WaitForSeconds(settings.CheckInterval);
            while (true)
            {
                SetMode(PickMode());
                yield return wait;
            }
        }

        private Mode PickMode()
        {
            if (cachedCamera == null || !cachedCamera.isActiveAndEnabled) cachedCamera = Camera.main;
            if (cachedCamera == null) return Mode.Glow;
            // The beams are no longer under the car, so TrafficViewRadius does not hide them: follow the lamp renderer instead.
            if (visibilityProbe != null && !visibilityProbe.enabled) return Mode.Off;
            float sqr = (cachedCamera.transform.position - transform.position).sqrMagnitude;
            float beamDistance = settings.BeamDistance;
            if (sqr <= beamDistance * beamDistance)
            {
                if (mode == Mode.Beams) return Mode.Beams;
                // A free slot goes to cars on screen (or right next to the camera).
                bool seen = visibilityProbe == null || visibilityProbe.isVisible || sqr < 15f * 15f;
                if (seen && beamCarCount < settings.MaxBeamCars) return Mode.Beams;
            }
            float glowDistance = settings.GlowDistance;
            return sqr <= glowDistance * glowDistance ? Mode.Glow : Mode.Off;
        }

        private void SetMode(Mode next)
        {
            if (next == mode || beamObject == null) return;
            if (mode == Mode.Beams) beamCarCount--;
            if (next == Mode.Beams) beamCarCount++;
            mode = next;
            if (next == Mode.Off)
            {
                beamObject.SetActive(false);
                return;
            }
            beamFilter.sharedMesh = next == Mode.Beams ? meshes.beams : meshes.glow;
            Follow();
            beamObject.SetActive(true);
        }

        // ---------------------------------------------------------------------------------------------------------------
        // Mesh (built once per car model, in the car's local space)
        // ---------------------------------------------------------------------------------------------------------------
        // broken: the headlight corners left out (never both).
        private ModelMeshes GetMeshes(VehicleLampCorner broken)
        {
            Vector3 left = leftLampPosition, right = rightLampPosition;
            bool hasLeft = (broken & VehicleLampCorner.FrontLeft) == 0;
            bool hasRight = (broken & VehicleLampCorner.FrontRight) == 0;
            string key = $"{settings.GetInstanceID()}|{Round(left)}|{Round(right)}|{(hasLeft ? "L" : "")}{(hasRight ? "R" : "")}";
            if (meshCache.TryGetValue(key, out ModelMeshes cached) && cached.beams != null) return cached;
            var built = new ModelMeshes { beams = BuildMesh(left, right, hasLeft, hasRight, true), glow = BuildMesh(left, right, hasLeft, hasRight, false) };
            built.beams.name = $"HeadlightBeams ({name})";
            built.glow.name = $"HeadlightGlow ({name})";
            meshCache[key] = built;
            return built;
        }

        private static string Round(Vector3 v) => $"{v.x:F2},{v.y:F2},{v.z:F2}";

        // From the headlight-only lamp geometry when the car has it, else from the combined lamp material's body.
        private void PlaceLamps(out Vector3 left, out Vector3 right)
        {
            Matrix4x4 toCar = transform.worldToLocalMatrix;
            bool hasHead = false, hasAny = false;
            Bounds head = default, any = default;
            IReadOnlyList<VehicleLights.LightSlot> slots = lights.Slots;
            for (int i = 0; i < slots.Count; i++)
            {
                VehicleLights.LightSlot slot = slots[i];
                Mesh mesh = SharedMeshOf(slot.renderer);
                if (mesh == null) continue;
                int sub = Mathf.Min(slot.materialIndex, mesh.subMeshCount - 1);
                Bounds b = TransformBounds(toCar * slot.renderer.transform.localToWorldMatrix, mesh.GetSubMesh(sub).bounds);
                if (slot.role == VehicleLightRole.Headlight)
                {
                    if (hasHead) head.Encapsulate(b); else head = b;
                    hasHead = true;
                }
                else if (slot.role == VehicleLightRole.Combined)
                {
                    if (hasAny) any.Encapsulate(b); else any = b;
                    hasAny = true;
                }
            }
            Light spot = lights.RealtimeHeadlights.Count > 0 ? lights.RealtimeHeadlights[0] : null;
            if (hasHead)
            {
                float x = head.extents.x * settings.LampSpread;
                left = new Vector3(head.center.x - x, head.center.y, head.max.z - 0.03f);
                right = new Vector3(head.center.x + x, head.center.y, head.max.z - 0.03f);
                return;
            }
            if (!hasAny) any = new Bounds(new Vector3(0f, 0.8f, 0f), new Vector3(1.8f, 1.3f, 4.6f));
            Vector2 range = settings.CombinedHeightRange;
            float y = spot != null
                ? (toCar * spot.transform.localToWorldMatrix).MultiplyPoint3x4(Vector3.zero).y
                : Mathf.Clamp(any.min.y + any.size.y * settings.CombinedLampHeight, range.x, range.y);
            float half = any.extents.x * settings.CombinedLampSpread;
            float z = any.max.z - 0.12f;
            left = new Vector3(any.center.x - half, y, z);
            right = new Vector3(any.center.x + half, y, z);
        }

        private static Mesh SharedMeshOf(Renderer r)
        {
            if (r == null) return null;
            if (r is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
            var filter = r.GetComponent<MeshFilter>();
            return filter != null ? filter.sharedMesh : null;
        }

        private static Bounds TransformBounds(Matrix4x4 m, Bounds b)
        {
            var result = new Bounds(m.MultiplyPoint3x4(b.center), Vector3.zero);
            for (int k = 0; k < 8; k++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f));
                result.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return result;
        }

        // Ground = the car's pivot height (every car prefab stands on y 0 of its root).
        private Mesh BuildMesh(Vector3 left, Vector3 right, bool hasLeft, bool hasRight, bool withBeams)
        {
            var positions = new List<Vector3>(64);
            var normals = new List<Vector3>(64);
            var tangents = new List<Vector4>(64);
            var uv0 = new List<Vector2>(64);
            var data = new List<Vector2>(64);
            var triangles = new List<int>(160);
            Vector3 forward = Vector3.forward;

            if (withBeams)
            {
                if (hasLeft) AddBeam(left, -1f);
                if (hasRight) AddBeam(right, 1f);
                AddPool();
            }
            if (hasLeft) AddGlow(left);
            if (hasRight) AddGlow(right);

            var mesh = new Mesh { hideFlags = HideFlags.DontSave };
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(1, data);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            Bounds bounds = mesh.bounds;
            bounds.Expand(4f); // billboarded glows and the pool lift
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            return mesh;

            void AddBeam(Vector3 lamp, float side)
            {
                Vector3 dir = Quaternion.Euler(settings.BeamDownTilt, side * settings.BeamOutwardYaw, 0f) * forward;
                Vector3 across = Vector3.Cross(Vector3.up, dir).normalized;
                Vector3 up = Vector3.Cross(dir, across);
                int sides = settings.BeamSides;
                float length = settings.BeamLength;
                float slope = (settings.BeamEndRadius - settings.BeamStartRadius) / length;
                int start = positions.Count;
                for (int ring = 0; ring < 2; ring++)
                {
                    Vector3 centre = lamp + dir * (length * ring);
                    float radius = ring == 0 ? settings.BeamStartRadius : settings.BeamEndRadius;
                    for (int j = 0; j <= sides; j++)
                    {
                        float angle = j * Mathf.PI * 2f / sides;
                        Vector3 offset = across * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                        Vector3 p = centre + offset * radius;
                        positions.Add(p);
                        normals.Add((offset - dir * slope).normalized);
                        tangents.Add(new Vector4(dir.x, dir.y, dir.z, 1f));
                        uv0.Add(new Vector2((float)j / sides, ring));
                        data.Add(new Vector2(0f, p.y));
                    }
                }
                for (int j = 0; j < sides; j++)
                {
                    int a = start + j, b = a + 1, c = start + sides + 1 + j, d = c + 1;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }

            // One headlight left: a narrower pool, shifted to its side.
            void AddPool()
            {
                bool both = hasLeft && hasRight;
                Vector3 mid = both ? (left + right) * 0.5f : Vector3.Lerp((left + right) * 0.5f, hasLeft ? left : right, 0.6f);
                float near = mid.z + settings.PoolStart;
                float far = near + settings.PoolLength;
                float half = settings.PoolWidth * (both ? 0.5f : 0.32f);
                float y = settings.PoolHeight;
                int start = positions.Count;
                AddPoolVertex(new Vector3(mid.x - half, y, near), new Vector2(-1f, 0f));
                AddPoolVertex(new Vector3(mid.x + half, y, near), new Vector2(1f, 0f));
                AddPoolVertex(new Vector3(mid.x + half, y, far), new Vector2(1f, 1f));
                AddPoolVertex(new Vector3(mid.x - half, y, far), new Vector2(-1f, 1f));
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
                triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
            }

            void AddPoolVertex(Vector3 p, Vector2 uv)
            {
                positions.Add(p);
                normals.Add(Vector3.up);
                tangents.Add(new Vector4(0f, 0f, 1f, 1f));
                uv0.Add(uv);
                data.Add(new Vector2(1f, 0f));
            }

            void AddGlow(Vector3 lamp)
            {
                Vector3 centre = lamp + forward * settings.GlowForward;
                int start = positions.Count;
                for (int k = 0; k < 4; k++)
                {
                    positions.Add(centre);
                    normals.Add(forward);
                    tangents.Add(new Vector4(0f, 0f, 1f, 1f));
                    uv0.Add(new Vector2(k == 0 || k == 3 ? -1f : 1f, k < 2 ? -1f : 1f));
                    data.Add(new Vector2(2f, 1f));
                }
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 1);
                triangles.Add(start); triangles.Add(start + 3); triangles.Add(start + 2);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            foreach (ModelMeshes m in meshCache.Values)
            {
                if (m.beams != null) Destroy(m.beams);
                if (m.glow != null) Destroy(m.glow);
            }
            meshCache.Clear();
            beamCarCount = 0;
            cachedCamera = null;
            warnedMissingSettings = false;
            appliedGlobals = null;
        }
    }
}
