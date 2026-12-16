using UnityEngine;

// Engine sound for the taxi (a plain moving model with no car physics, so RCC's engine audio is not there). Idle when standing,
// the low and high recordings cross-fading and rising in pitch with its speed, measured from how far it moved each frame.
[DisallowMultipleComponent]
public class TaxiEngineSound : MonoBehaviour
{
    public AudioClip idle, low, high;
    [Range(0f, 1f)] public float volume = 0.55f;
    [Tooltip("Speed (m/s) that counts as top speed for the pitch.")]
    public float topSpeed = 14f;
    public Vector2 lowPitch = new Vector2(0.72f, 1.25f);
    public Vector2 highPitch = new Vector2(0.75f, 1.4f);

    AudioSource idleSource, lowSource, highSource;
    Vector3 lastPosition;
    float speed;

    void Start()
    {
        idleSource = Make(idle);
        lowSource = Make(low);
        highSource = Make(high);
        lastPosition = transform.position;
    }

    AudioSource Make(AudioClip clip)
    {
        if (clip == null) return null;
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 6f;
        source.maxDistance = 90f;
        source.volume = 0f;
        source.time = Random.Range(0f, clip.length);
        source.Play();
        return source;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 moved = transform.position - lastPosition;
        lastPosition = transform.position;
        moved.y = 0f;
        // Teleports (spawning, the skip cut) are not speed.
        float now = moved.magnitude / dt;
        if (now > 60f) now = speed;
        speed = Mathf.Lerp(speed, now, 1f - Mathf.Exp(-6f * dt));

        float t = Mathf.Clamp01(speed / Mathf.Max(1f, topSpeed));
        float moving = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(speed / 1.5f));
        float highShare = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.85f, t));
        if (idleSource != null) idleSource.volume = volume * (1f - moving);
        if (lowSource != null)
        {
            lowSource.volume = volume * moving * (1f - highShare * 0.8f);
            lowSource.pitch = Mathf.Lerp(lowPitch.x, lowPitch.y, t);
        }
        if (highSource != null)
        {
            highSource.volume = volume * moving * highShare;
            highSource.pitch = Mathf.Lerp(highPitch.x, highPitch.y, t);
        }
    }
}
