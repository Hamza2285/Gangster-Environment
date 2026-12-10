using System.Collections;
using System.Text;
using OpenworldCrime.Player;
using OpenworldCrime.Police;
using OpenworldCrime.Vehicles;
using UnityEngine;

namespace OpenworldCrime.DevTools
{
    /// <summary>
    /// Dev probe (play mode only, added by hand / MCP, never saved in a scene): gets wanted stars outside the airport in one of
    /// the airport cars on the causeway's beach end, drives it (RCC external input) over the causeway, through the gate onto the
    /// apron, gets out, then logs every few seconds where the police cars and officers are - how many made it into the airport.
    /// Start: PoliceAirportProbe.Begin(folder); read <see cref="Log"/> once <see cref="Done"/>.
    /// </summary>
    public class PoliceAirportProbe : MonoBehaviour
    {
        public bool Done { get; private set; }
        public string Log => log.ToString();
        public int Stars = 3;
        public string ShotFolder = "";

        private readonly StringBuilder log = new StringBuilder();

        public static PoliceAirportProbe Begin(string folder, int stars)
        {
            var probe = new GameObject("PoliceAirportProbe").AddComponent<PoliceAirportProbe>();
            probe.ShotFolder = folder;
            probe.Stars = stars;
            return probe;
        }

        private static bool InAirport(Vector3 p) => p.x < -468f && p.x > -770f && p.z > -532f && p.z < 262f;

        private IEnumerator Start()
        {
            // Keyboard mode: RCC's mobile buttons would overwrite the external throttle with their own (0).
            FindFirstObjectByType<OpenworldCrime.Controls.ControlsModeManager>().SetMobile(false);
            var interaction = FindFirstObjectByType<PlayerVehicleInteraction>();
            GameObject player = interaction.gameObject;
            var gp = player.GetComponent<InvectorGamePlayer>();
            Transform cars = GameObject.Find("Airport/Parked Cars") != null ? GameObject.Find("Airport/Parked Cars").transform : null;
            var adapter = cars != null ? cars.GetComponentInChildren<RCCVehicleAdapter>() : null;
            if (adapter == null)
            {
                log.AppendLine("no airport car found");
                Done = true;
                yield break;
            }
            var car = adapter.GetComponent<RCC_CarControllerV3>();
            var body = adapter.GetComponent<Rigidbody>();
            adapter.SetDormant(false);
            body.isKinematic = false;
            adapter.transform.SetPositionAndRotation(new Vector3(-336f, 28.4f, -134f), Quaternion.Euler(0f, 270f, 0f));
            body.position = adapter.transform.position;
            body.rotation = adapter.transform.rotation;
            yield return new WaitForSeconds(0.5f);
            Transform enter = adapter.GetEnterPoint();
            gp.Teleport(enter.position - enter.forward * 0.6f, enter.eulerAngles.y);
            yield return new WaitForSeconds(0.5f);
            interaction.RequestEnter(adapter);
            float t = 0f;
            while (interaction.State != VehicleInteractionState.InVehicle && t < 10f) { t += Time.deltaTime; yield return null; }
            log.AppendLine($"in car at the beach end of the causeway: {interaction.State}");

            WantedManager wanted = WantedManager.Instance;
            wanted.SetWanted(Stars, false);
            log.AppendLine($"wanted: {wanted.Stars} stars");
            t = 0f;
            float nearest = float.MaxValue;
            while (t < 40f)
            {
                nearest = NearestCar(adapter.transform.position);
                if (nearest < 220f || t >= 8f) break;
                t += 0.5f;
                yield return new WaitForSeconds(0.5f);
            }
            log.AppendLine($"police car within {nearest:F0} m after {t:F0} s (outside the airport); cars out: {PoliceCarUnit.Active.Count}");
            Shot("police_a_stars_outside");

            // Drive in: west along the causeway (z = -134), through the gate onto the apron.
            car.externalController = true;
            car.throttleInput = 0.7f;
            car.brakeInput = 0f;
            car.handbrakeInput = 0f;
            t = 0f;
            float slowestOnCauseway = float.MaxValue;
            while (adapter.transform.position.x > -575f && t < 40f)
            {
                Vector3 p = adapter.transform.position;
                car.throttleInput = 0.7f;
                car.steerInput = Mathf.Clamp((p.z + 134f) * 0.12f, -0.35f, 0.35f) * (adapter.transform.forward.x > 0f ? 1f : -1f);
                if (p.x < -360f && p.x > -385f) slowestOnCauseway = Mathf.Min(slowestOnCauseway, car.speed);
                t += Time.deltaTime;
                yield return null;
            }
            log.AppendLine($"drove in: {adapter.transform.position} after {t:F1} s; slowest past the old boulder spot {slowestOnCauseway:F0} km/h");
            car.throttleInput = 0f;
            car.brakeInput = 1f;
            yield return new WaitForSeconds(3f);
            car.brakeInput = 0f;
            car.externalController = false;
            Shot("police_b_parked_apron");
            yield return new WaitForSeconds(4f);
            log.AppendLine("exit car: " + interaction.RequestExit());
            yield return new WaitForSeconds(2f);
            gp.Teleport(new Vector3(-600f, 27.8f, -150f), 90f); // on foot on the apron, away from the car
            log.AppendLine($"on foot at {player.transform.position}");

            for (int i = 0; i < 20; i++)
            {
                yield return new WaitForSeconds(3f);
                int carsIn = 0, officersIn = 0, redirects = 0;
                var sb = new StringBuilder();
                foreach (PoliceCarUnit unit in PoliceCarUnit.Active)
                {
                    if (InAirport(unit.transform.position)) carsIn++;
                    if (unit.TryGetComponent(out PoliceCarAreaAccess access)) redirects += access.Redirects;
                    sb.Append($" car {unit.State} {Flat(unit.transform.position)} {unit.Speed:F0}m/s;");
                }
                foreach (PoliceOfficerUnit officer in PoliceOfficerUnit.Active)
                {
                    if (InAirport(officer.transform.position)) officersIn++;
                    sb.Append($" cop {Flat(officer.transform.position)};");
                }
                log.AppendLine($"t+{i * 3 + 3,2}s stars {wanted.Stars} ({wanted.State}) cars in airport {carsIn}/{PoliceCarUnit.Active.Count}, officers in airport {officersIn}/{PoliceOfficerUnit.Active.Count}, redirects {redirects} |{sb}");
                if (i == 4 || i == 9 || i == 14) Shot("police_c_inside_" + i);
            }
            Done = true;
        }

        private static string Flat(Vector3 p) => $"({p.x:F0},{p.z:F0})";

        private static float NearestCar(Vector3 from)
        {
            float best = float.MaxValue;
            foreach (PoliceCarUnit unit in PoliceCarUnit.Active) best = Mathf.Min(best, Vector3.Distance(unit.transform.position, from));
            return best;
        }

        private void Shot(string name)
        {
            if (!string.IsNullOrEmpty(ShotFolder)) ScreenCapture.CaptureScreenshot(ShotFolder + "/" + name + ".png");
        }
    }
}
