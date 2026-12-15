using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Authored set-up of Chapter 4 "The Delivery" (configuration only, never changed at run time): Ruiz's call after the hit
    /// list, the meeting with Don Emelio outside the club, the car, the police tip-off on the way, the drop-off at the waterfront
    /// warehouse, the dialogue and the reward. <see cref="DeliveryMission"/> plays it.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Story/Delivery Mission", fileName = "DeliveryMission")]
    public class DeliveryMissionData : ScriptableObject
    {
        [Header("Mission")]
        public string missionId = "chapter4_delivery";
        [Tooltip("Starts once this story mission is done (Chapter 3, the hit list).")]
        public string afterMissionId = "chapter3_hit_list";
        public string title = "THE DELIVERY";
        [Min(0)] public int reward = 10000;

        [Header("Prefabs")]
        [Tooltip("Don Emelio.")]
        public MissionNpc emelioPrefab;
        [Tooltip("Dex, Emelio's right hand.")]
        public MissionNpc dexPrefab;
        [Tooltip("Ruiz (same as Chapters 2 and 3).")]
        public MissionNpc ruizPrefab;
        [Tooltip("Emelio's two men at the warehouse.")]
        public MissionNpc dockManPrefabA;
        public MissionNpc dockManPrefabB;
        [Tooltip("The car Jason delivers (a drivable RCC car prefab).")]
        public GameObject carPrefab;
        [Tooltip("Paint colour index of the car (VehiclePaintVariants; -1 keeps the random pick).")]
        public int carColourIndex = 1;
        [Tooltip("Ground marker + Royal Aces map blip at the meeting.")]
        public GameObject meetingMarkerPrefab;
        [Tooltip("Yellow ground marker + blip (over the car, at the drop-off).")]
        public GameObject objectiveMarkerPrefab;
        [Tooltip("The Royal Aces board on the club wall (stays up for good, it is Emelio's place).")]
        public GameObject signPrefab;
        [Tooltip("The mission screen (only created when no other mission made one).")]
        public GameObject hudPrefab;

        [Header("Ruiz's call (after the hit list)")]
        [Tooltip("Seconds of free roam after Chapter 3 before Ruiz calls.")]
        [Min(0f)] public float callDelay = 25f;
        [Tooltip("Seconds it rings before it counts as missed; he calls again after Call Retry Delay.")]
        [Min(5f)] public float ringSeconds = 30f;
        [Min(5f)] public float callRetryDelay = 40f;
        public string callerName = "RUIZ";
        public MissionLine[] callLines = new MissionLine[0];
        public string notificationCaller = "RUIZ";
        [TextArea(1, 3)] public string notificationText = "Royal Aces, by the club. The Don is waiting. Look for the crown on your map.";

        [Header("The meeting (outside the club)")]
        public Vector3 emelioPosition;
        public float emelioYaw;
        public Vector3 dexPosition;
        public float dexYaw;
        public Vector3 ruizPosition;
        public float ruizYaw;
        [Tooltip("Where Jason stands in the cutscene (feet).")]
        public Vector3 jasonStandPosition;
        public Vector3 carPosition;
        public float carYaw;
        public Vector3 signPosition;
        public float signYaw;
        [Tooltip("Wide opening shot of the cutscene: camera position and the point it looks at.")]
        public Vector3 establishingCamera;
        public Vector3 establishingLookAt;
        [Tooltip("Shot onto the car's trunk: camera position and the point it looks at (used on Trunk Shot Line).")]
        public Vector3 trunkCamera;
        public Vector3 trunkLookAt;
        [Tooltip("Index of the meeting line shown with the trunk shot (-1: none).")]
        public int trunkShotLine = -1;
        [Min(1f)] public float meetingRadius = 3.5f;
        public MissionLine[] meetingLines = new MissionLine[0];

        [Header("The drive")]
        public Vector3 dropOffPosition;
        public float dropOffYaw;
        [Tooltip("The car counts as delivered within this distance of the drop-off (and slow).")]
        [Min(2f)] public float dropOffRadius = 7f;
        [Tooltip("The police are tipped off once the car is this share of the way from the club to the docks (straight line)...")]
        [Range(0.1f, 0.9f)] public float tipOffAtShare = 0.45f;
        [Tooltip("...or after this many seconds at the wheel, whichever comes first.")]
        [Min(10f)] public float tipOffMaxSeconds = 80f;
        [Range(1, 5)] public int tipOffStars = 3;
        [Tooltip("Police cars put on the road ahead of the car when the tip-off comes (the dispatcher sends more for the stars).")]
        [Range(0, 3)] public int ambushCars = 2;
        [Tooltip("How far ahead along the route (m) the ambush cars appear.")]
        [Min(60f)] public float ambushDistance = 220f;
        [Tooltip("Seconds out of the car before the mission fails.")]
        [Min(3f)] public float abandonSeconds = 10f;
        public MissionLine[] tipOffLines = new MissionLine[0];
        public MissionLine[] lostCopsLines = new MissionLine[0];

        [Header("The drop-off (waterfront warehouse)")]
        [Tooltip("Where Jason stands once he is out (feet) and the men by the trunk (feet, yaw).")]
        public Vector3 dropJasonPosition;
        public float dropJasonYaw;
        public Vector3 dockManAPosition;
        public float dockManAYaw;
        public Vector3 dockManBPosition;
        public float dockManBYaw;
        [Tooltip("Where the two men stand at the trunk for the last shot, and that shot's camera.")]
        public Vector3 dockManATrunkPosition;
        public Vector3 dockManBTrunkPosition;
        public Vector3 dropTrunkCamera;
        public Vector3 dropTrunkLookAt;
        [Tooltip("Where Jason is put for the last shot (walking off, out of the picture).")]
        public Vector3 dropJasonAwayPosition;
        public MissionLine[] dropOffLines = new MissionLine[0];
        [Tooltip("The men at the trunk once Jason has turned his back (the player hears it, Jason does not).")]
        public MissionLine[] trunkLines = new MissionLine[0];

        [Header("Passed")]
        public string bossCallerName = "DON EMELIO";
        public MissionLine[] passedCallLines = new MissionLine[0];
        [Tooltip("Seconds after MISSION PASSED before Emelio calls.")]
        [Min(0f)] public float passedCallDelay = 5f;

        [Header("Objectives / warnings")]
        public string objectiveMeeting = "Meet Don Emelio at the Royal Aces.";
        public string objectiveTalk = "Get out and talk to him.";
        public string objectiveGetIn = "Get in Don Emelio's car.";
        public string objectiveDrive = "Take the car to the warehouse at the docks.";
        public string objectiveLoseCops = "Lose the cops.";
        public string warningGetBackIn = "Get back in the car";
        public string warningLoseCopsFirst = "Lose the cops first";
        public string meterLabel = "CAR";
        [TextArea(1, 3)] public string passedText = "The Don is happy with you. Stay close to your phone. - R";
    }
}
