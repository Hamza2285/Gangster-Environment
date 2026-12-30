//----------------------------------------------
//            Realistic Car Controller
//
// Copyright © 2014 - 2020 BoneCracker Games
// http://www.bonecrackergames.com
// Buğra Özdoğanlar
//
//----------------------------------------------

using UnityEngine;
using System.Collections;

/// <summary>
/// Exhaust based on Particle System. Based on vehicle controller's throttle situation.
/// </summary>
[AddComponentMenu("BoneCracker Games/Realistic Car Controller/Misc/RCC Exhaust")]
public class RCC_Exhaust : RCC_Core {

	// Getting an Instance of Main Shared RCC Settings.
	#region RCC Settings Instance

	private RCC_Settings RCCSettingsInstance;
	private RCC_Settings RCCSettings {
		get {
			if (RCCSettingsInstance == null) {
				RCCSettingsInstance = RCC_Settings.Instance;
				return RCCSettingsInstance;
			}
			return RCCSettingsInstance;
		}
	}

	#endregion

	private RCC_CarControllerV3 carController;
	private ParticleSystem particle;
	private ParticleSystem.EmissionModule emission;
	public ParticleSystem flame;
	private ParticleSystem.EmissionModule subEmission;

	private Light flameLight;
	private LensFlare lensFlare;

	public float flareBrightness = 1f;
	private float finalFlareBrightness;

	public float flameTime = 0f;
	private AudioSource flameSource;

	public Color flameColor = Color.red;
	public Color boostFlameColor = Color.blue;

	public bool previewFlames = false;

	public float minEmission = 5f;
	public float maxEmission = 50f;

	public float minSize = 2.5f;
	public float maxSize = 5f;

	public float minSpeed = .5f;
	public float maxSpeed = 5f;

	void Start () {

		if (RCCSettings.dontUseAnyParticleEffects) {
			Destroy (gameObject);
			return;
		}

		carController = GetComponentInParent<RCC_CarControllerV3>();
		particle = GetComponent<ParticleSystem>();
		emission = particle.emission;

		if(flame){

			subEmission = flame.emission;
			flameLight = flame.GetComponentInChildren<Light>();
			flameSource = NewAudioSource(RCCSettings.audioMixer, gameObject, "Exhaust Flame AudioSource", 10f, 25f, .5f, RCCSettings.exhaustFlameClips[0], false, false, false);
			flameLight.renderMode = RCCSettings.useLightsAsVertexLights ? LightRenderMode.ForceVertex : LightRenderMode.ForcePixel;

		}

		if (flame)
			ModernFlame();

		lensFlare = GetComponentInChildren<LensFlare> ();

		if (flameLight) {

			if (flameLight.flare != null)
				flameLight.flare = null;

		}

	}

	void Update () {

		if(!carController || !particle)
			return;

		Smoke ();
		Flame ();

		if (lensFlare)
			LensFlare ();

	}

	void Smoke(){

		if (carController.engineRunning) {

			var main = particle.main;

			if (carController.speed < 20) {

				if (!emission.enabled)
					emission.enabled = true;

				if (carController.throttleInput > .35f) {

					emission.rateOverTime = maxEmission;
					main.startSpeed = maxSpeed;
					main.startSize = maxSize;

				} else {
					
					emission.rateOverTime = minEmission;
					main.startSpeed = minSpeed;
					main.startSize = minSize;

				}

			} else {

				if (emission.enabled)
					emission.enabled = false;

			}

		} else {

			if (emission.enabled)
				emission.enabled = false;

		}

	}

	void Flame(){

		if(carController.engineRunning){

			var main = flame.main;

			if(carController.throttleInput >= .25f)
				flameTime = 0f;

			if(((carController.useExhaustFlame && carController.engineRPM >= 5000 && carController.engineRPM <= 5500 && carController.throttleInput <= .25f && flameTime <= .5f) || carController.boostInput >= .75f) || previewFlames){

				flameTime += Time.deltaTime;
				subEmission.enabled = true;
				SetCore(true);

				if(flameLight)
					flameLight.intensity = flameSource.pitch * 3f * Random.Range(.25f, 1f) ;

				if(carController.boostInput >= .75f && flame){
					main.startColor = boostFlameColor;
					flameLight.color = main.startColor.color;
				}else{
					main.startColor = flameColor;
					flameLight.color = main.startColor.color;
				}

				if(!flameSource.isPlaying){
					flameSource.clip = RCCSettings.exhaustFlameClips[Random.Range(0, RCCSettings.exhaustFlameClips.Length)];
					flameSource.Play();
				}

			}else{

				subEmission.enabled = false;
				SetCore(false);

				if(flameLight)
					flameLight.intensity = 0f;
				if(flameSource.isPlaying)
					flameSource.Stop();

			}

		}else{

			if(emission.enabled)
				emission.enabled = false;

			subEmission.enabled = false;
			SetCore(false);

			if(flameLight)
				flameLight.intensity = 0f;
			if(flameSource.isPlaying)
				flameSource.Stop();

		}

	}

	// --- Exhaust flame look -------------------------------------------------------------------------------------------
	// The kit's flame was one or two metre wide puffs of the smoke sprite tinted orange: it read as an old effect. It is
	// rebuilt here on every car: a short, fast, animated flame jet (the car-fire flipbook, additive) stretched along the
	// pipe, with a small blue-white core inside it, a warm-to-red fade and a shorter, livelier light.
	private ParticleSystem flameCore;
	private ParticleSystem.EmissionModule coreEmission;
	private static Material flameMaterial;
	private static bool flameMaterialLoaded;

	private void SetCore(bool on){

		if (flameCore)
			coreEmission.enabled = on;

	}

	private void ModernFlame(){

		if (!flameMaterialLoaded) {
			flameMaterialLoaded = true;
			flameMaterial = Resources.Load<Material>("Effects/M_ExhaustFlame");
		}
		if (!flameMaterial)
			return;

		flameColor = new Color(1f, .93f, .82f, 1f);			// the flipbook brings the colour: only a warm tint
		boostFlameColor = new Color(.55f, .8f, 1f, 1f);		// nitro: blue flames

		StyleFlame(flame, false);

		GameObject coreObject = Instantiate(flame.gameObject, flame.transform);
		coreObject.name = "RCCExhaustFlameCore";
		coreObject.transform.localPosition = Vector3.zero;
		coreObject.transform.localRotation = Quaternion.identity;
		coreObject.transform.localScale = Vector3.one;
		// The copy keeps no light of its own (the original's light still flickers with the flame).
		foreach (Light l in coreObject.GetComponentsInChildren<Light>(true)) {
			if (l.gameObject == coreObject)
				l.enabled = false;
			else
				Destroy(l.gameObject);
		}
		foreach (Transform child in coreObject.transform)
			if (child.GetComponent<ParticleSystem>() == null)
				Destroy(child.gameObject);
		flameCore = coreObject.GetComponent<ParticleSystem>();
		StyleFlame(flameCore, true);
		coreEmission = flameCore.emission;
		coreEmission.enabled = false;
		flameCore.Play();

		if (flameLight) {
			flameLight.range = 3.5f;
			flameLight.color = new Color(1f, .55f, .2f);
		}

	}

	private static void StyleFlame(ParticleSystem ps, bool core){

		ParticleSystem.MainModule main = ps.main;
		main.simulationSpace = ParticleSystemSimulationSpace.Local;
		main.startLifetime = core ? new ParticleSystem.MinMaxCurve(.04f, .07f) : new ParticleSystem.MinMaxCurve(.07f, .13f);
		main.startSpeed = core ? new ParticleSystem.MinMaxCurve(5f, 7f) : new ParticleSystem.MinMaxCurve(6f, 10f);
		main.startSize = core ? new ParticleSystem.MinMaxCurve(.1f, .16f) : new ParticleSystem.MinMaxCurve(.26f, .46f);
		main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
		main.maxParticles = core ? 24 : 40;
		if (core)
			main.startColor = new Color(.7f, .85f, 1f, 1f);

		ParticleSystem.EmissionModule emission = ps.emission;
		emission.rateOverTime = core ? 60f : 75f;

		ParticleSystem.ShapeModule shape = ps.shape;
		shape.enabled = true;
		shape.shapeType = ParticleSystemShapeType.Cone;
		shape.angle = core ? 2f : 7f;
		shape.radius = .02f;

		ParticleSystem.TextureSheetAnimationModule sheet = ps.textureSheetAnimation;
		sheet.enabled = true;
		sheet.mode = ParticleSystemAnimationMode.Grid;
		sheet.numTilesX = 6;
		sheet.numTilesY = 6;
		sheet.animation = ParticleSystemAnimationType.WholeSheet;
		sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 35f);
		sheet.cycleCount = 1;

		ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
		colour.enabled = true;
		Gradient g = new Gradient();
		if (core)
			g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(.6f, .8f, 1f), 1f) },
				new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.8f, .5f), new GradientAlphaKey(0f, 1f) });
		else
			g.SetKeys(new[] { new GradientColorKey(new Color(1f, .95f, .75f), 0f), new GradientColorKey(new Color(1f, .6f, .2f), .45f), new GradientColorKey(new Color(.9f, .2f, .05f), 1f) },
				new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .1f), new GradientAlphaKey(.75f, .55f), new GradientAlphaKey(0f, 1f) });
		colour.color = g;

		ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
		size.enabled = true;
		AnimationCurve curve = new AnimationCurve(new Keyframe(0f, .55f), new Keyframe(.35f, 1f), new Keyframe(1f, .35f));
		size.size = new ParticleSystem.MinMaxCurve(1f, curve);

		ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
		velocity.enabled = false;

		ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
		r.sharedMaterial = flameMaterial;
		r.renderMode = ParticleSystemRenderMode.Stretch;
		r.velocityScale = core ? .03f : .045f;
		r.lengthScale = core ? 1.6f : 1.3f;
		r.sortingFudge = core ? -1f : 0f;
		r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
		r.receiveShadows = false;

	}

	private void LensFlare(){

		if (!RCC_SceneManager.Instance.activePlayerCamera)
			return;

		float distanceTocam = Vector3.Distance(transform.position, RCC_SceneManager.Instance.activePlayerCamera.thisCam.transform.position);
		float angle = Vector3.Angle(transform.forward,  RCC_SceneManager.Instance.activePlayerCamera.thisCam.transform.position - transform.position);

		if(angle != 0)
			finalFlareBrightness = flareBrightness * (4 / distanceTocam) * ((100f - (1.11f * angle)) / 100f) / 2f;

		lensFlare.brightness = finalFlareBrightness * flameLight.intensity;
		lensFlare.color = flameLight.color;

	}

}
