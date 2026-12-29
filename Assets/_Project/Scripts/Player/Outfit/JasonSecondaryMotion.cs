using System;
using UnityEngine;

namespace OpenworldCrime
{
    /// <summary>Drives bounded, pre-baked secondary shapes after the animator has sampled.
    /// Does not own clothing toggles, materials, texture coordinates, or bone transforms.</summary>
    [DisallowMultipleComponent, DefaultExecutionOrder(180)]
    [AddComponentMenu("Character/Jason Secondary Motion")]
    public sealed class JasonSecondaryMotion : MonoBehaviour
    {
        public const string First = "Jason_Follow", Second = "Jason_Flutter";
        [Header("Fabric and hair")]
        public bool clothMotion = true;
        [Range(0,1)] public float clothStrength = .84f;
        public bool hairMotion = true;
        [Range(0,1)] public float hairStrength = .74f;
        [Range(0,1)] public float breeze = .14f;
        [Range(0,1)] public float damping = .56f;
        [Header("Mobile")]
        public bool distanceFade = true;
        [Min(1)] public float fullDistance = 5;
        [Min(2)] public float stopDistance = 16;
        public Camera distanceCamera;

        [Serializable]
        public struct Part
        {
            [HideInInspector] public string label;
            [HideInInspector] public SkinnedMeshRenderer renderer;
            [Range(0,1)] public float strength;
            [HideInInspector] public Mesh expected;
            [HideInInspector] public int first, second;
            [HideInInspector] public bool hair, bottom;
            [NonSerialized] public float lastA, lastB;
        }
        [Tooltip("Per-garment limits. Only the visible pieces are driven.")]
        public Part[] garments = Array.Empty<Part>();
        [HideInInspector] public Transform hips, chest, head, leftFoot, rightFoot;
        [HideInInspector] public Renderer cap;
        Animator animator;
        Camera cachedCamera;
        float cameraTimer, elapsed, phase, hairPhase, intensity, headIntensity, travelSpeed;
        float swing, swingV, lastStride;
        // x selects the trailing side, y sets the amount of lift and backward sweep.
        Vector2 waveOffset, waveVelocity;
        float stepAge, stepRate, wavePace, waveAirPhase;
        int leadingFoot;
        bool tracking;
        Vector3 lastHips, lastHead, lastBody, lastRoot, previousTravel;
        Quaternion lastChestRotation, lastHeadRotation;
        static readonly int TPose = Animator.StringToHash("T-Pose");

        void Awake() { animator = GetComponent<Animator>(); }
        void OnDisable() { ResetMotion(); }
        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || (animator && animator.enabled && animator.speed == 0)) return;
            float distance = 0;
            if (distanceFade)
            {
                cameraTimer -= dt;
                if (!distanceCamera && cameraTimer <= 0)
                {
                    cachedCamera = Camera.main;
                    cameraTimer = .75f;
                }
                var cam = distanceCamera ? distanceCamera : cachedCamera;
                if (cam) distance = Vector3.Distance(cam.transform.position, hips ? hips.position : transform.position);
            }
            elapsed += dt;
            if (distanceFade && distance > fullDistance && distance < stopDistance && elapsed < 1f/30f) return;
            bool rest = animator && animator.isActiveAndEnabled && animator.isInitialized &&
                        animator.runtimeAnimatorController && animator.layerCount > 0 &&
                        animator.GetCurrentAnimatorStateInfo(0).shortNameHash == TPose;
            Step(elapsed, rest, distance);
            elapsed = 0;
        }

        public void ResetMotion()
        {
            tracking = false;
            ResetWaves();
            swing = swingV = phase = hairPhase = intensity = headIntensity = travelSpeed = elapsed = 0;
            for (int n=0;n<garments.Length;n++) Set(ref garments[n],0,0,true);
        }

        static void Set(ref Part part,float a,float b,bool force=false)
        {
            var r = part.renderer;
            if (!r || !part.expected || r.sharedMesh != part.expected || part.first==part.second) return;
            float threshold = part.hair ? .09f : .045f;
            if (force || Mathf.Abs(a-part.lastA)>threshold || (a==0 && part.lastA!=0))
            {
                r.SetBlendShapeWeight(part.first,a);
                part.lastA=a;
            }
            if (force || Mathf.Abs(b-part.lastB)>threshold || (b==0 && part.lastB!=0))
            {
                r.SetBlendShapeWeight(part.second,b);
                part.lastB=b;
            }
        }
        void ResetWaves()
        {
            waveOffset = waveVelocity = Vector2.zero;
            stepAge = stepRate = wavePace = 0f;
            waveAirPhase = 0f;
            leadingFoot = 0;
        }

        // Detect foot passes with a dead zone. In-place walks can have wider strides
        // than sprints, so use the interval between passes to scale the response.
        float WavePace(float stride, float dt, float response)
        {
            stepAge += dt;
            int side = stride > .065f ? 1 : stride < -.065f ? -1 : 0;
            if (side != 0 && side != leadingFoot)
            {
                if (leadingFoot != 0 && stepAge >= .19f)
                    stepRate = Mathf.InverseLerp(.48f, .32f, stepAge);
                leadingFoot = side;
                stepAge = 0f;
            }
            if (stepAge > .56f) stepRate = 0f;
            wavePace = Mathf.Lerp(wavePace, Mathf.Max(stepRate, Mathf.InverseLerp(.38f, .94f, travelSpeed)), response);
            return wavePace;
        }

        // Integrate a damped spring using the midpoint rule. Velocity is measured in
        // units of natural frequency, keeping the same response at 30 and 60 Hz.
        void FollowWaves(Vector2 target, float dt)
        {
            // Subdivide slow preview frames and hitches to avoid ringing. Step resets
            // gaps over 240 ms, so this is one iteration at 30+ fps and at most six.
            int steps = Mathf.CeilToInt(24f * dt);
            float h = 13f * dt / steps;
            float drag = Mathf.Lerp(.94f, 1.68f, damping);
            float gain = 2f * h / (1f + h * (drag + h));
            for (int i=0; i<steps; ++i)
            {
                var dv = (target - waveOffset - (h + drag) * waveVelocity) * gain;
                waveOffset += h * (2f * waveVelocity + dv);
                waveVelocity += dv;
            }
        }

        // Public for the existing editor timeline and isolated PlayableGraph pose tests.
        public void Step(float dt, bool isTPose, float cameraDistance)
        {
            float fade = distanceFade ? 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(fullDistance,
                         Mathf.Max(fullDistance+.1f,stopDistance),cameraDistance)) : 1;
            if (!isActiveAndEnabled || isTPose || !hips || !chest || !head || fade<=0 ||
                (!clothMotion && !hairMotion))
            {
                if (tracking) ResetMotion();
                return;
            }
            if (dt<=0) return;
            var root = transform.position;
            var hp=transform.InverseTransformPoint(hips.position);
            var cp=transform.InverseTransformPoint(chest.position);
            var np=transform.InverseTransformPoint(head.position);
            var cr=chest.rotation;
            var nr=head.rotation;
            // In-place Mixamo locomotion has no root velocity. Use leg cadence too.
            float stride=leftFoot && rightFoot ?
                transform.InverseTransformVector(leftFoot.position-rightFoot.position).z : 0;
            if (!tracking || dt>.24f || (root-lastRoot).sqrMagnitude>1.44f ||
                (hp-lastHips).sqrMagnitude>.12f)
            {
                if (tracking) ResetMotion();
                lastRoot=root; lastHips=hp; lastBody=cp; lastHead=np;
                lastChestRotation=cr; lastHeadRotation=nr;
                previousTravel=Vector3.zero;
                lastStride=stride;
                tracking=true;
                return;
            }
            dt=Mathf.Max(.001f,dt);
            var travel=(root-lastRoot)/dt;
            var impulse=transform.InverseTransformDirection((travel-previousTravel)/dt);
            var waist=(hp-lastHips)/dt;
            var torso=(cp-lastBody)/dt;
            var neck=(np-lastHead)/dt;
            float yaw=Vector3.Dot(Vector3.Cross(lastChestRotation*Vector3.forward,cr*Vector3.forward),transform.up)/dt;
            float nod=Vector3.Dot(Vector3.Cross(lastHeadRotation*Vector3.forward,nr*Vector3.forward),transform.up)/dt;
            float cadence=Mathf.Clamp01(Mathf.Abs(stride-lastStride)/(dt*7.8f));
            lastStride=stride;
            float bodySpeed = Mathf.Clamp01(waist.magnitude*.83f + torso.magnitude*.46f + .3f*cadence
                                + Quaternion.Angle(lastChestRotation,cr)/dt*.0021f + travel.magnitude*.128f);
            float headSpeed = Mathf.Clamp01(neck.magnitude*.50f + Quaternion.Angle(lastHeadRotation,nr)/dt*.003f
                                + .42f*bodySpeed+.18f*cadence);
            previousTravel=travel;lastRoot=root;lastHips=hp;lastBody=cp;lastHead=np;
            lastChestRotation=cr;lastHeadRotation=nr;
            float response=1-Mathf.Exp(-dt*Mathf.Lerp(15,6,damping));
            intensity=Mathf.Lerp(intensity,bodySpeed,response);
            headIntensity=Mathf.Lerp(headIntensity,headSpeed,response);
            travelSpeed=Mathf.Lerp(travelSpeed,Mathf.Clamp01(travel.magnitude*.21f),response);
            phase = Mathf.Repeat(phase+dt*(3.8f+intensity*10.7f),Mathf.PI*2);
            hairPhase = Mathf.Repeat(hairPhase+dt*(5.2f+headIntensity*11.2f),Mathf.PI*2);
            float kick=Mathf.Clamp(-impulse.x*.042f+impulse.z*.012f,-.62f,.62f);
            float air=Mathf.Sin(phase)*breeze;
            float lateral = -waist.x*1.32f-torso.x*.55f-yaw*.24f+kick+air+.35f*stride;
            float follow=Mathf.Lerp(.065f,.21f,damping);
            swing=Mathf.SmoothDamp(swing,Mathf.Clamp(lateral,-1,1),ref swingV,follow,20,dt);
            float puff=Mathf.Clamp01(.038f+.32f*breeze+.52f*intensity+.19f*travelSpeed+
                       .19f*Mathf.Abs(swing)+Mathf.Min(.20f,.10f*Mathf.Abs(waist.y)+.009f*Mathf.Abs(impulse.z)));
            float clothBalance=.5f+.5f*Mathf.Clamp(swing*1.36f+(.27f*intensity+.85f*breeze)*Mathf.Sin(phase),-1,1);
            bool cover = cap && cap.enabled && cap.gameObject.activeInHierarchy;
            float cloth=clothMotion ? 100*fade*Mathf.Clamp01(clothStrength)*puff : 0;
            // Drive both fitted hairstyles from one inertial response. A planted
            // scalp stays fixed while the crown and ends have separate bend masks.
            bool wavesActive = false;
            float bend=0f, rise=0f;
            for (int i=0;i<garments.Length;i++)
            {
                ref var p=ref garments[i];
                if (!p.renderer || !p.renderer.enabled || !p.renderer.gameObject.activeInHierarchy)
                {
                    if(p.lastA!=0 || p.lastB!=0)Set(ref p,0,0);
                    continue;
                }
                if(!p.hair)
                {
                    float amplitude=cloth*Mathf.Clamp01(p.strength);
                    float w=p.bottom ? 1-clothBalance : clothBalance;
                    Set(ref p,amplitude*w,amplitude*(1-w));
                    continue;
                }
                if(!hairMotion || cover || hairStrength<=0f)
                {
                    Set(ref p,0,0);
                    continue;
                }
                if(!wavesActive)
                {
                    float pace=WavePace(stride,dt,response);
                    float gait=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.46f,
                        Mathf.Max(headIntensity,travelSpeed)));
                    // Short irregular gusts. Keep the phase continuous when Jason
                    // starts walking, turns or comes to rest.
                    waveAirPhase=Mathf.Repeat(waveAirPhase+dt*(1.63f+.47f*gait),Mathf.PI*2f);
                    float gust=.65f*Mathf.Sin(2f*waveAirPhase)+.25f*Mathf.Sin(3f*waveAirPhase+.7f)
                              +.17f*Mathf.Sin(5f*waveAirPhase+1.9f);
                    float billow=Mathf.Sin(3f*waveAirPhase-.45f);
                    float wind=Mathf.Clamp01(breeze*5.7f);
                    float trail=Mathf.Clamp(-.95f*neck.x-.24f*nod,-.52f,.52f);
                    float strideDrive=Mathf.Clamp(stride*1.48f,-1,1);
                    float sway=trail+kick+wind*((1-.72f*gait)*gust+.11f*Mathf.Sin(hairPhase))
                              +gait*strideDrive*Mathf.Lerp(.68f,1.14f,pace);
                    float bounce=Mathf.Clamp(-.53f*neck.y+.012f*(impulse.z-impulse.y),-.43f,.43f);
                    float sweep=wind*(.49f+.30f*billow)*(1-.75f*gait)+
                                gait*(.34f+.17f*pace)+.15f*cadence+.16f*travelSpeed+bounce;
                    FollowWaves(new Vector2(Mathf.Clamp(sway,-1,1),Mathf.Clamp01(sweep)),dt);
                    float range=.67f+.055f*gait+.255f*pace;
                    bend=range*Mathf.Clamp(waveOffset.x,-1,1);
                    rise=range*Mathf.Clamp01(waveOffset.y);
                    wavesActive=true;
                }
                // The classic cards were authored in the opposite order. Use sum
                // for lift and difference for swing. Never multiply swing by lift.
                bool classic=p.label=="MaleHair_Classic";
                float x=classic ? -Mathf.Clamp(bend*1.035f,-1,1) : bend;
                float sum=Mathf.Max(Mathf.Abs(x),rise);
                float scale=50f*fade*Mathf.Clamp01(hairStrength)*Mathf.Clamp01(p.strength);
                Set(ref p,scale*(sum+x),scale*(sum-x));
            }
            if (!wavesActive) ResetWaves();
        }
    }
}
