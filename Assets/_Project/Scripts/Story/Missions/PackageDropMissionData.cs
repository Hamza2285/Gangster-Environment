using System;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>One subtitle line of a mission dialogue: "SPEAKER:  line".</summary>
    [Serializable]
    public class MissionLine
    {
        public string speaker = "";
        [TextArea(1, 3)] public string line = "";
        [Tooltip("Seconds on screen. 0 = from the length of the line.")]
        [Min(0f)] public float seconds;
        [Tooltip("Optional recording of the line (subtitles only when empty). With a clip the line stays up as long as it plays.")]
        public AudioClip voice;

        public float Duration => voice != null ? voice.length + 0.3f
            : seconds > 0f ? seconds : Mathf.Clamp(1.6f + line.Length * 0.055f, 2.4f, 5.5f);
    }

    /// <summary>
    /// Authored set-up of the Chapter 2 story mission "The Drop" (configuration only, never changed at run time): the people,
    /// the boat, where everything is in the city, the dialogue and the reward. <see cref="PackageDropMission"/> plays it.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Story/Package Drop Mission", fileName = "PackageDropMission")]
    public class PackageDropMissionData : ScriptableObject
    {
        [Header("Mission")]
        public string missionId = "chapter2_package_drop";
        public string title = "THE DROP";
        [Min(0)] public int reward = 5000;

        [Header("Prefabs")]
        [Tooltip("The man who brings Don Emelio's message (and pays at the end).")]
        public MissionNpc contactPrefab;
        [Tooltip("The partner sitting in the boat who picks the packages up.")]
        public MissionNpc partnerPrefab;
        public GameObject boatPrefab;
        public FloatingPackage packagePrefab;
        [Tooltip("Ground marker + map blip for the contact (\"?\" blip).")]
        public GameObject contactMarkerPrefab;
        [Tooltip("Ground marker + map blip for places to go (the port, the shore).")]
        public GameObject objectiveMarkerPrefab;
        [Tooltip("The white plane that flies over and drops the packages (visual only).")]
        public DropPlaneFlyover planePrefab;
        public GameObject hudPrefab;

        [Header("Places")]
        [Tooltip("Where the contact stands (feet) and which way he faces (yaw), when there are no contact spots.")]
        public Vector3 contactPosition = new Vector3(-118f, 27.77f, -540.5f);
        public float contactYaw = 180f;
        [Tooltip("Pavements round the city where the contact can wait. When the mission starts the one about " +
                 "contactDistance from the player is taken (never one closer than contactMinDistance), and kept for the debrief.")]
        public ContactSpot[] contactSpots = new ContactSpot[0];
        [Min(0f)] public float contactDistance = 350f;
        [Min(0f)] public float contactMinDistance = 220f;
        [Tooltip("Where the boat floats at the dock (water line) and its heading.")]
        public Vector3 dockedBoatPosition = new Vector3(-245f, 25.9f, -840f);
        public float dockedBoatYaw = 112f;
        [Tooltip("Marker on the dock beside the boat (where the player walks to).")]
        public Vector3 dockMarkerPosition = new Vector3(-248f, 27.8f, -836f);
        [Tooltip("Where the cutscene starts the boat at sea, and its heading.")]
        public Vector3 cutsceneBoatStart = new Vector3(-250f, 25.9f, -900f);
        public float cutsceneBoatYaw = 160f;
        [Tooltip("Where the player gets the boat back after the cutscene.")]
        public Vector3 controlBoatPosition = new Vector3(-215f, 25.9f, -985f);
        public float controlBoatYaw = 160f;
        [Tooltip("Where the five packages come down (water surface).")]
        public Vector3[] packagePositions =
        {
            new Vector3(-200f, 25.9f, -1010f), new Vector3(-170f, 25.9f, -1035f), new Vector3(-215f, 25.9f, -1060f),
            new Vector3(-150f, 25.9f, -1075f), new Vector3(-185f, 25.9f, -1100f),
        };
        [Tooltip("The plane's flight: from, to (world), and the height above the water it drops from.")]
        public Vector3 planeFrom = new Vector3(-420f, 95f, -950f);
        public Vector3 planeTo = new Vector3(60f, 95f, -1150f);
        [Tooltip("Where to bring the boat back (water line next to the dock).")]
        public Vector3 shoreBoatPosition = new Vector3(-245f, 25.9f, -840f);
        [Min(2f)] public float shoreRadius = 12f;

        [Header("Rules")]
        [Min(1f)] public float contactRadius = 3.2f;
        [Min(1f)] public float dockRadius = 3f;
        [Tooltip("The partner can grab a package within this distance of the boat.")]
        [Min(1f)] public float pickupRadius = 4.5f;
        [Tooltip("... and only below this speed (m/s).")]
        [Min(1f)] public float pickupMaxSpeed = 9f;
        [Tooltip("Leaving this far from the drop zone (m) warns, then fails the mission.")]
        [Min(50f)] public float dropZoneRadius = 420f;
        [Min(1f)] public float leaveAreaGraceSeconds = 12f;
        [Tooltip("Seconds the player may be out of the boat while packages are left before the mission fails.")]
        [Min(5f)] public float abandonBoatSeconds = 30f;

        [Header("Phone")]
        public string notificationCaller = "UNKNOWN NUMBER";
        [Tooltip("Recordings of the unknown caller's phone call, one per line: UNKNOWN, JASON, UNKNOWN, UNKNOWN, JASON. " +
                 "A line without one is shown as a subtitle only.")]
        public AudioClip[] notificationVoices = new AudioClip[5];
        [TextArea(1, 3)] public string notificationText = "Don Emelio has work for you. A friend waits {0}. Come alone.";

        [Header("Dialogue")]
        public MissionLine[] briefingLines = new MissionLine[0];
        public MissionLine[] boatLines = new MissionLine[0];
        [Tooltip("Index of the boat line on which the plane comes over.")]
        [Min(0)] public int planeLineIndex = 3;
        [Tooltip("What the partner says per package (1st, 2nd, ...).")]
        public MissionLine[] pickupLines = new MissionLine[0];
        public MissionLine[] debriefLines = new MissionLine[0];

        [Header("Objectives")]
        [Tooltip("{0}: the contact spot's place (\"in Old Town\").")]
        public string objectiveMeet = "Meet Don Emelio's man {0}.";
        public string objectivePort = "Go to the boat at the port.";
        public string objectiveBoard = "Get in the boat.";
        public string objectiveCollect = "Collect the packages.";
        public string objectiveShore = "Take the packages back to the port.";
        public string objectiveLeaveBoat = "Get out of the boat.";
        public string objectiveReturn = "Meet Don Emelio's man {0}.";
        public string warningArea = "Get back to the drop zone!";
        public string warningBoat = "Get back in the boat!";
    }

    /// <summary>A pavement where the chapter 2 contact can wait: feet position, facing, and the place for the texts.</summary>
    [Serializable]
    public class ContactSpot
    {
        [Tooltip("Shown in the objective and the phone message: \"in Old Town\", \"by the old market\".")]
        public string place = "in the city";
        public Vector3 position;
        public float yaw;
    }
}
