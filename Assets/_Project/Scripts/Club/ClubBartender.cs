using System.Collections;
using UnityEngine;

namespace OpenworldCrime.Club
{
    /// <summary>
    /// The club's bartender behind the counter. Idles between her loop states (cross-faded now and then, coroutine, no
    /// Update) and, when <see cref="Serve"/> is called by the <see cref="ClubBar"/>, turns to the customer, plays the serve
    /// state and goes back to idling. State names must exist on layer 0 of the Animator's controller.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClubBartender : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [Tooltip("Loop states played while nobody is served.")]
        [SerializeField] private string[] idleStates = { "Idle", "Talk" };
        [SerializeField] private string serveState = "Serve";
        [Tooltip("Where the serve state's clip starts (seconds) and how long it plays.")]
        [SerializeField, Min(0f)] private float serveStartSeconds = 0f;
        [SerializeField, Min(0.2f)] private float serveSeconds = 1.6f;
        [Tooltip("Seconds between idle state changes (x = min, y = max).")]
        [SerializeField] private Vector2 idleSwitchInterval = new Vector2(7f, 14f);
        [SerializeField, Min(0f)] private float crossFade = 0.35f;
        [SerializeField, Min(0.05f)] private float turnSeconds = 0.35f;

        public bool IsServing { get; private set; }
        public float ServeSeconds => serveSeconds;

        private int[] idleHashes;
        private int serveHash;
        private int idleIndex;
        private Quaternion homeRotation;
        private Coroutine idleRoutine;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (animator == null || idleStates.Length == 0)
            {
                Debug.LogWarning($"[{nameof(ClubBartender)}] '{name}' has no Animator or no idle states.", this);
                enabled = false;
                return;
            }
            idleHashes = new int[idleStates.Length];
            for (int i = 0; i < idleStates.Length; i++) idleHashes[i] = Animator.StringToHash(idleStates[i]);
            serveHash = Animator.StringToHash(serveState);
            homeRotation = transform.rotation;
        }

        private void OnEnable()
        {
            if (idleHashes == null) return;
            IsServing = false;
            transform.rotation = homeRotation;
            idleIndex = 0;
            animator.Play(idleHashes[0], 0, Random.value);
            idleRoutine = StartCoroutine(IdleRoutine());
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            idleRoutine = null;
            IsServing = false;
        }

        /// <summary>Turns to <paramref name="customer"/> and plays the serve state, then idles again.</summary>
        public void Serve(Vector3 customer)
        {
            if (!isActiveAndEnabled || idleHashes == null) return;
            if (idleRoutine != null) StopCoroutine(idleRoutine);
            idleRoutine = null;
            StartCoroutine(ServeRoutine(customer));
        }

        private IEnumerator ServeRoutine(Vector3 customer)
        {
            IsServing = true;
            Vector3 flat = customer - transform.position;
            flat.y = 0f;
            Quaternion facing = flat.sqrMagnitude > 0.01f ? Quaternion.LookRotation(flat) : homeRotation;
            animator.CrossFadeInFixedTime(serveHash, crossFade, 0, serveStartSeconds);
            yield return Turn(transform.rotation, facing);
            yield return new WaitForSeconds(Mathf.Max(0f, serveSeconds - turnSeconds));
            idleIndex = 0;
            animator.CrossFadeInFixedTime(idleHashes[0], crossFade * 1.5f, 0, Random.value);
            IsServing = false;
            yield return new WaitForSeconds(1.5f);
            yield return Turn(transform.rotation, homeRotation);
            idleRoutine = StartCoroutine(IdleRoutine());
        }

        private IEnumerator IdleRoutine()
        {
            if (idleHashes.Length < 2) yield break;
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(idleSwitchInterval.x, idleSwitchInterval.y));
                idleIndex = (idleIndex + 1) % idleHashes.Length;
                animator.CrossFadeInFixedTime(idleHashes[idleIndex], crossFade, 0, Random.value * 2f);
            }
        }

        private IEnumerator Turn(Quaternion from, Quaternion to)
        {
            for (float t = 0f; t < turnSeconds; t += Time.deltaTime)
            {
                transform.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0f, 1f, t / turnSeconds));
                yield return null;
            }
            transform.rotation = to;
        }
    }
}
