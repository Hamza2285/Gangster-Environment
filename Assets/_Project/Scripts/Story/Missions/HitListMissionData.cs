using System;
using UnityEngine;

namespace OpenworldCrime.Story.Missions
{
    /// <summary>One armed man standing with a target.</summary>
    [Serializable]
    public class HitListGuard
    {
        public MissionHostile prefab;
        [Tooltip("Offset from the target (metres, world axes) and the way he faces (yaw).")]
        public Vector3 offset;
        public float yaw;
        public MissionHostile.Activity activity = MissionHostile.Activity.Stand;
    }

    /// <summary>One man on the list: who he is, where he is, what he does there, who guards him.</summary>
    [Serializable]
    public class HitListTarget
    {
        public string name = "Target";
        public MissionHostile prefab;
        [Tooltip("Where he is in the city (feet; for a seated target the seat surface) and which way he faces.")]
        public Vector3 position;
        public float yaw;
        public MissionHostile.Activity activity = MissionHostile.Activity.Stand;
        [Tooltip("Seated: how far below the seat point the feet are (the sit clip's hip height above its root is matched here).")]
        [Min(0f)] public float seatDrop = 0.45f;
        [Min(1)] public int health = 70;
        [Tooltip("A line on the phone when he is dead.")]
        [TextArea(1, 2)] public string killedText = "One down.";
        public HitListGuard[] guards = new HitListGuard[0];
    }

    /// <summary>
    /// Authored set-up of Chapter 3 "The List" (configuration only, never changed at run time): Mia's ride after the boat job,
    /// the "emilioMission" meeting with Ruiz, the gun shop, the three targets and their guards, the dialogue and the reward.
    /// <see cref="HitListMission"/> plays it.
    /// </summary>
    [CreateAssetMenu(menuName = "OpenworldCrime/Story/Hit List Mission", fileName = "HitListMission")]
    public class HitListMissionData : ScriptableObject
    {
        [Header("Mission")]
        public string missionId = "chapter3_hit_list";
        [Tooltip("Starts once this story mission is done (Chapter 2, the boat).")]
        public string afterMissionId = "chapter2_package_drop";
        public string title = "THE LIST";
        [Min(0)] public int reward = 8000;

        [Header("Prefabs")]
        [Tooltip("Ruiz, Don Emelio's man (same as Chapter 2).")]
        public MissionNpc contactPrefab;
        [Tooltip("Ground marker + \"emilioMission\" map blip where Ruiz waits.")]
        public GameObject meetingMarkerPrefab;
        [Tooltip("Red arrow over a target's head + his red map blip (follows him).")]
        public GameObject targetMarkerPrefab;
        [Tooltip("Small red map blip on each guard (follows him).")]
        public GameObject guardBlipPrefab;
        [Tooltip("The mission screen (only created when no other mission made one).")]
        public GameObject hudPrefab;

        [Header("Mia's ride (after the boat job)")]
        [Tooltip("Seconds of free roam after Chapter 2 before Mia calls.")]
        [Min(0f)] public float miaCallDelay = 20f;
        [Tooltip("Seconds before she calls again after a missed call or a failed ride.")]
        [Min(5f)] public float miaRetryDelay = 45f;
        [Tooltip("Replaces the ride's lines from index 0 (call 0-4, pick-up 5-6, chat 7-10, drop-off 11-13): \"MIA:  ...\".")]
        public MissionLine[] rideLines = new MissionLine[0];

        [Header("The meeting (\"emilioMission\")")]
        public string notificationCaller = "UNKNOWN NUMBER";
        [TextArea(1, 3)] public string notificationText = "Don Emelio has another job. Ruiz is waiting. Look for EM on your map.";
        [Tooltip("Where Ruiz stands (feet) and which way he faces.")]
        public Vector3 meetingPosition;
        public float meetingYaw;
        [Min(1f)] public float contactRadius = 3.2f;
        public MissionLine[] briefingLines = new MissionLine[0];
        [Tooltip("Said (and the cash handed over) when Jason cannot afford the cheapest gun.")]
        public MissionLine[] cashLines = new MissionLine[0];

        [Header("The gun")]
        [Tooltip("Cash Ruiz makes sure Jason has for a gun (the cheapest pistol plus a little).")]
        [Min(0)] public int gunMoney = 700;

        [Header("The targets")]
        public HitListTarget[] targets = new HitListTarget[0];
        [Tooltip("Guards notice the player within this distance (on foot or in a slow car).")]
        [Min(1f)] public float guardNoticeRadius = 9f;
        [Tooltip("A target notices the player within this distance (on foot or in a slow car): unarmed he runs, armed he fights.")]
        [Min(1f)] public float targetNoticeRadius = 12f;
        [Tooltip("A shot by the player within this distance of a group alerts it.")]
        [Min(5f)] public float hearShotRadius = 45f;
        [Tooltip("Shown on the phone when the targets are given.")]
        [TextArea(2, 5)] public string targetsText = "";
        [Tooltip("Word in front of the kill counter on the mission HUD (\"TARGETS  1 / 3\").")]
        public string counterLabel = "TARGETS";
        [TextArea(1, 3)] public string passedText = "Three for three. The Don is pleased.";

        [Header("Objectives")]
        public string objectiveMeeting = "Meet Don Emelio's man.";
        public string objectiveTalk = "Get out and talk to him.";
        public string objectiveGunShop = "Go to the gun shop and buy a gun.";
        public string objectiveBuy = "Buy a gun.";
        public string objectiveLeaveShop = "Leave the gun shop.";
        [Tooltip("Seconds the camera shows the gun shop when it opens.")]
        [Min(0f)] public float shopShotSeconds = 3.5f;
        public string objectiveTargets = "Kill the three targets.";
    }
}
