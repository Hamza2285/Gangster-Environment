using OpenworldCrime.Shops;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>
    /// Authored set-up of Chapter 5 "The Showroom" (configuration only, never changed at run time): Emelio's call after the
    /// delivery, the meeting at the Royal Aces, the showroom (opened by this chapter), the paint shop, the street race the Don
    /// bets on, the dialogue and the reward. <see cref="ShowroomRaceMission"/> plays it.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Story/Showroom Race Mission", fileName = "ShowroomRaceMission")]
    public class ShowroomRaceMissionData : ScriptableObject
    {
        [Header("Mission")]
        public string missionId = "chapter5_showroom_race";
        [Tooltip("Starts once this story mission is done (Chapter 4, the delivery).")]
        public string afterMissionId = "chapter4_delivery";
        public string title = "THE SHOWROOM";
        [Min(0)] public int reward = 15000;

        [Header("Prefabs")]
        public MissionNpc emelioPrefab;
        public MissionNpc dexPrefab;
        public MissionNpc ruizPrefab;
        [Tooltip("The rival racer at the start line.")]
        public MissionNpc rivalPrefab;
        [Tooltip("Ground marker + Royal Aces map blip at the meeting.")]
        public GameObject meetingMarkerPrefab;
        [Tooltip("Yellow ground marker + blip (showroom door, paint shop, race start).")]
        public GameObject objectiveMarkerPrefab;
        [Tooltip("The mission screen (only created when no other mission made one).")]
        public GameObject hudPrefab;
        [Tooltip("The showroom's cars (to give the bought car back on a retry).")]
        public ShowroomCatalog catalog;

        [Header("The call (after the delivery)")]
        [Min(0f)] public float callDelay = 30f;
        [Min(5f)] public float ringSeconds = 30f;
        [Min(5f)] public float callRetryDelay = 40f;
        public string callerName = "DON EMELIO";
        public MissionLine[] callLines = new MissionLine[0];
        public string notificationCaller = "RUIZ";
        [TextArea(1, 3)] public string notificationText = "The Don is at the Royal Aces. He has a present for you.";

        [Header("The meeting (Royal Aces)")]
        public Vector3 emelioPosition;
        public float emelioYaw;
        public Vector3 dexPosition;
        public float dexYaw;
        public Vector3 ruizPosition;
        public float ruizYaw;
        public Vector3 jasonStandPosition;
        public Vector3 establishingCamera;
        public Vector3 establishingLookAt;
        [Min(1f)] public float meetingRadius = 4.6f;
        public MissionLine[] meetingLines = new MissionLine[0];

        [Header("The showroom")]
        [Tooltip("The showroom's street door (marker and GPS).")]
        public Vector3 showroomDoor;
        [Tooltip("Who pays for the car (shown on the BUY button).")]
        public string sponsorName = "THE DON";
        [Tooltip("Lines over play once Jason drives off in the new car.")]
        public MissionLine[] boughtLines = new MissionLine[0];

        [Tooltip("Seconds of the look at the showroom, and later at the garage, when they open.")]
        [Min(0f)] public float unlockShotSeconds = 3.5f;

        [Header("The paint (the petrol station garage nearest to the car)")]
        public MissionLine[] paintedLines = new MissionLine[0];

        [Header("The race")]
        [Tooltip("RaceDefinition id of the race the Don bets on (an \"Always\" race, so it runs day and night).")]
        public string raceId = "race_downtown_dash";
        [Tooltip("Where Jason's car stops at the start (within the race's start trigger) and its heading.")]
        public Vector3 raceCarPosition;
        public float raceCarYaw;
        public Vector3 raceDexPosition;
        public float raceDexYaw;
        public Vector3 raceRivalPosition;
        public float raceRivalYaw;
        [Tooltip("Where Jason stands for the start-line talk.")]
        public Vector3 raceJasonPosition;
        public Vector3 raceEstablishingCamera;
        public Vector3 raceEstablishingLookAt;
        [Min(4f)] public float raceArriveRadius = 14f;
        public MissionLine[] raceLines = new MissionLine[0];
        [Tooltip("Seconds the race results stay up before the mission goes on.")]
        [Min(1f)] public float resultsSeconds = 4f;

        [Header("Passed")]
        public string bossCallerName = "DON EMELIO";
        public MissionLine[] passedCallLines = new MissionLine[0];
        [Min(0f)] public float passedCallDelay = 6f;
        [TextArea(1, 3)] public string passedText = "Nice driving. The Don will call. - R";

        [Header("Objectives / warnings")]
        public string objectiveMeeting = "Meet Don Emelio at the Royal Aces.";
        public string objectiveTalk = "Get out and talk to him.";
        public string objectiveShowroom = "Go to the car showroom.";
        public string objectivePickCar = "Pick a car. The Don pays.";
        public string objectivePaint = "Take your new car to the garage.";
        public string objectivePaintPick = "Pick a colour.";
        public string objectiveRace = "Drive to the race start.";
        public string objectiveWin = "Win the race for the Don.";
        public string objectiveBackInCar = "Get back in your car.";
        public string warningLoseCopsFirst = "Lose the cops first";
        public string warningOwnCar = "Use your new car";
        public string meterLabel = "CAR";
    }
}
