using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Authored set-up of Chapter 6 "The Betrayal", the finale (configuration only, never changed at run time): Emelio's call,
    /// the airport (the jeep, the rat's jet and its runway), the reveal, the police-guarded helicopter at the port, the rooftop
    /// helipad, the betrayal, the countdown and the parachute escape, the dialogue and the final caption.
    /// <see cref="BetrayalMission"/> plays it.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Story/Betrayal Mission", fileName = "BetrayalMission")]
    public class BetrayalMissionData : ScriptableObject
    {
        [Header("Mission")]
        public string missionId = "chapter6_betrayal";
        [Tooltip("Starts once this story mission is done (Chapter 5, the showroom race).")]
        public string afterMissionId = "chapter5_showroom_race";
        public string title = "THE BETRAYAL";

        [Header("Prefabs")]
        public MissionNpc emelioPrefab;
        public MissionNpc dexPrefab;
        [Tooltip("The rat on the jet.")]
        public MissionNpc ratPrefab;
        [Tooltip("Yellow ground marker + blip.")]
        public GameObject objectiveMarkerPrefab;
        [Tooltip("The mission screen (only created when no other mission made one).")]
        public GameObject hudPrefab;
        [Tooltip("The jeep left at the airport gate (drivable RCC car).")]
        public GameObject jeepPrefab;
        [Tooltip("The rat's jet (story-only copy of the airport jet with RunawayPlane).")]
        public RunawayPlane jetPrefab;
        [Tooltip("The helicopter at the port (the drivable one).")]
        public GameObject helicopterPrefab;
        [Tooltip("Story-only copy of the helicopter Emelio flies off in.")]
        public ScriptedAircraft escapeHelicopterPrefab;
        [Tooltip("The parachute bag on the roof (the game's pickup).")]
        public GameObject parachutePickupPrefab;
        [Tooltip("Explosions and fires on the building when the countdown runs out (visual only).")]
        public GameObject explosionPrefab;
        public GameObject firePrefab;
        public AudioClip explosionSound;

        [Header("The call (after the showroom race)")]
        [Min(0f)] public float callDelay = 30f;
        [Min(5f)] public float ringSeconds = 30f;
        [Min(5f)] public float callRetryDelay = 40f;
        public string callerName = "DON EMELIO";
        public MissionLine[] callLines = new MissionLine[0];
        public string notificationCaller = "RUIZ";
        [TextArea(1, 3)] public string notificationText = "Jeep's at the airport gate. Ferro's jet is on the apron. Move.";

        [Header("The airport")]
        public Vector3 jeepPosition;
        public float jeepYaw;
        public Vector3 jetStartPosition;
        public float jetStartYaw;
        [Tooltip("Taxi route to the runway's start (the last point is the start of the take-off roll).")]
        public Vector3[] taxiPath = new Vector3[0];
        [Tooltip("The far end of the runway (the take-off roll heads there).")]
        public Vector3 runwayEnd;
        [Tooltip("Seconds after Jason gets in the jeep before the jet moves.")]
        [Min(0f)] public float jetStartDelay = 3f;
        [Tooltip("Once the jet is this high (m) it is gone.")]
        [Min(1f)] public float escapedHeight = 6f;
        public MissionLine[] airportLines = new MissionLine[0];
        [Tooltip("Retry from the reveal: the crippled jet's spot and heading.")]
        public Vector3 crashedJetPosition;
        public float crashedJetYaw;

        [Header("The reveal (cutscene at the crippled jet)")]
        [Tooltip("Where the rat crawls out, relative to the jet (local: x right, z forward).")]
        public Vector3 ratLocalOffset = new Vector3(-3.2f, 0f, 2f);
        [Tooltip("Where Jason stands, relative to the jet.")]
        public Vector3 jasonLocalOffset = new Vector3(-6f, 0f, 3.2f);
        [Tooltip("Wide shot, relative to the jet: camera and look-at point.")]
        public Vector3 revealCameraLocal = new Vector3(-16f, 3.5f, 14f);
        public Vector3 revealLookAtLocal = new Vector3(0f, 2f, 0f);
        public MissionLine[] revealLines = new MissionLine[0];
        [Tooltip("The knock-out line (the screen goes dark after it).")]
        public MissionLine knockOutLine = new MissionLine();
        [Tooltip("Emelio on the phone after the reveal (over play).")]
        public MissionLine[] afterRevealLines = new MissionLine[0];

        [Header("The port (the helicopter)")]
        [Tooltip("Name of the scene's own helicopter on the port pad (hidden while the mission's one stands there).")]
        public string sceneHelicopterName = "Helicopter - Yatch_Port";
        public Vector3 helicopterPosition;
        public float helicopterYaw;
        [Tooltip("Police officers on foot guarding the helicopter.")]
        public Vector3[] guardPositions = new Vector3[0];
        [Tooltip("Police cars put on the road by the port when the alarm goes.")]
        [Range(0, 4)] public int policeCars = 2;
        [Tooltip("Jason this close to the helicopter (m): the police see him (stars, guards, cars).")]
        [Min(10f)] public float alarmRadius = 85f;
        [Range(1, 5)] public int alarmStars = 3;
        public MissionLine[] portLines = new MissionLine[0];

        [Header("The flight and the helipad")]
        [Tooltip("Middle of the rooftop helipad (on the pad).")]
        public Vector3 helipadPosition;
        [Min(2f)] public float landRadius = 8f;
        [Min(0.2f)] public float maxLandSpeed = 2f;
        [Range(2f, 30f)] public float maxLandTilt = 12f;
        public MissionLine[] flightLines = new MissionLine[0];

        [Header("The betrayal (rooftop cutscene)")]
        public Vector3 emelioRoofPosition;
        public Vector3 dexRoofPosition;
        [Tooltip("Where Jason stands once out of the helicopter.")]
        public Vector3 jasonRoofPosition;
        public Vector3 roofCamera;
        public Vector3 roofLookAt;
        [Tooltip("Shot from Jason's side up at the helicopter leaving: camera (the helicopter is looked at).")]
        public Vector3 liftOffCamera;
        public MissionLine[] betrayalLines = new MissionLine[0];
        [Tooltip("Lines while the helicopter lifts off (Emelio on the radio, Dex shouting).")]
        public MissionLine[] escapeLines = new MissionLine[0];
        [Tooltip("Where Emelio's helicopter flies off to.")]
        public Vector3 escapeTarget;

        [Header("The escape")]
        [Min(5f)] public float countdownSeconds = 20f;
        public Vector3 parachutePosition;
        [Tooltip("The roof: within this distance (m) of the helipad and not lower than Roof Drop below it.")]
        [Min(10f)] public float roofRadius = 45f;
        [Min(2f)] public float roofDrop = 5f;
        [Tooltip("Landed: this far (m) below the helipad, on foot and still.")]
        [Min(5f)] public float landedDrop = 12f;
        [Tooltip("Explosions on the building, in order (world points).")]
        public Vector3[] explosionPoints = new Vector3[0];
        [Tooltip("Shot of the burning roof from the street after the landing: camera and look-at point.")]
        public Vector3 endingCamera;
        public Vector3 endingLookAt;
        public MissionLine[] endingLines = new MissionLine[0];

        [Header("Passed")]
        public string endCaptionTitle = "ALL NIGHT";
        [TextArea(1, 3)] public string endCaptionText = "Emelio got away. Jason didn't run.";

        [Header("Objectives / warnings")]
        public string objectiveJeep = "Get in the jeep at the airport gate.";
        public string objectiveRam = "Ram Ferro's jet before it takes off!";
        public string objectiveBackInJeep = "Get back in the jeep.";
        public string objectivePort = "Steal the helicopter at the port.";
        public string objectiveFight = "Fight your way to the helicopter.";
        public string objectiveFly = "Fly the helicopter to the helipad on the tower.";
        public string objectiveLand = "Land on the helipad. Slow and level.";
        public string objectiveBackInHeli = "Get back in the helicopter.";
        public string objectiveParachute = "Grab the parachute!";
        public string objectiveJump = "Jump off the roof and open the parachute!";
        public string objectiveLand2 = "Land safely.";
        public string meterJet = "JET SPEED";
        public string meterBomb = "BOMB";
        public string warningJump = "JUMP!";
    }
}
