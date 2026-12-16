using OpenworldCrime.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

// While a call is answered and the character is on foot, the right hand comes up to the ear holding a phone (humanoid hand IK
// on top of whatever the body is doing, so walking and running carry on). Fades in on answering and out when the call ends.
// Not in a car or on a bike (the seated driver is a separate model there), and not while a gun is in the hands (Invector's
// own hand IK holds the gun after this runs).
// Added at run time to every playable character's Animator (the ones with PlayerVehicleIK), on every scene load.
[DisallowMultipleComponent]
public class PhoneCallPose : MonoBehaviour
{
    [Tooltip("Seconds to raise / lower the phone.")]
    public float fadeSeconds = 0.3f;
    [Tooltip("Where the phone sits against the head, in head space as the character faces (x = right, y = up, z = forward), metres.")]
    public Vector3 earOffset = new Vector3(0.085f, 0.06f, 0.045f);
    [Tooltip("Where the hand holds it, from the phone, in the same space.")]
    public Vector3 handFromPhone = new Vector3(0.035f, -0.09f, -0.01f);
    [Tooltip("Hand turn on top of facing the head (degrees), tuned so the palm wraps the phone.")]
    public Vector3 handTurn = new Vector3(0f, -90f, 180f);
    [Tooltip("Where the elbow points, from the shoulder, in character space (x = out, y = up, z = forward), metres.")]
    public Vector3 elbowHint = new Vector3(0.25f, -0.35f, 0.2f);

    Animator animator;
    Transform head, hand;
    PlayerVehicleInteraction interaction;
    Invector.vShooter.vShooterManager shooter;
    GameObject phone;
    float weight;

    static Material phoneMaterial;
    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHook() => hooked = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!hooked) { hooked = true; SceneManager.sceneLoaded += (scene, mode) => AddToCharacters(); }
        AddToCharacters();
    }

    static void AddToCharacters()
    {
        foreach (var ik in FindObjectsByType<PlayerVehicleIK>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (ik.GetComponent<Animator>() != null && ik.GetComponent<PhoneCallPose>() == null) ik.gameObject.AddComponent<PhoneCallPose>();
    }

    void Awake()
    {
        animator = GetComponent<Animator>();
        interaction = GetComponentInParent<PlayerVehicleInteraction>();
        shooter = GetComponentInParent<Invector.vShooter.vShooterManager>();
        if (animator != null && animator.isHuman)
        {
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        }
    }

    void OnDisable()
    {
        weight = 0f;
        if (phone != null) phone.SetActive(false);
    }

    void OnDestroy()
    {
        if (phone != null) Destroy(phone);
    }

    bool Wanted()
    {
        if (head == null || hand == null || !PhoneUI.OnCall) return false;
        if (interaction == null || interaction.State != VehicleInteractionState.OnFoot) return false;
        var player = GamePlayer.Current;
        if (player == null || !transform.IsChildOf(player.transform)) return false;   // only the character being played
        return !GunInHands();
    }

    bool GunInHands()
    {
        if (shooter == null) return false;
        var weapon = shooter.CurrentWeapon;
        return weapon != null && weapon.gameObject.activeInHierarchy;
    }

    void Update()
    {
        weight = Mathf.MoveTowards(weight, Wanted() ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, fadeSeconds));
    }

    // The head as the character faces: its position, and the character's own right / up / forward (the head bone's axes differ
    // per rig, the character's do not).
    void PhonePose(out Vector3 phonePosition, out Quaternion facing)
    {
        Quaternion body = transform.rotation;
        // Follow the head's turn left / right, but stay upright.
        Vector3 look = Vector3.ProjectOnPlane(head.rotation * Quaternion.Inverse(Quaternion.LookRotation(transform.forward)) * transform.forward, Vector3.up);
        facing = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : body;
        phonePosition = head.position + facing * earOffset;
    }

    void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != 0 || weight <= 0f || head == null) return;
        PhonePose(out Vector3 phoneAt, out Quaternion facing);
        float w = Mathf.SmoothStep(0f, 1f, weight);
        Vector3 handAt = phoneAt + facing * handFromPhone;
        // Palm toward the head, fingers up along the phone: the right hand's T-pose (fingers +x, palm -y) turned that way.
        Quaternion handRotation = facing * Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(0f, 180f, 0f) * Quaternion.Euler(handTurn);
        animator.SetIKPositionWeight(AvatarIKGoal.RightHand, w);
        animator.SetIKPosition(AvatarIKGoal.RightHand, handAt);
        animator.SetIKRotationWeight(AvatarIKGoal.RightHand, w);
        animator.SetIKRotation(AvatarIKGoal.RightHand, handRotation);
        var shoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        if (shoulder != null)
        {
            animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, w);
            animator.SetIKHintPosition(AvatarIKHint.RightElbow, shoulder.position + transform.rotation * elbowHint);
        }
    }

    // The phone itself: against the ear, standing up along the side of the head, screen out.
    void LateUpdate()
    {
        bool show = weight > 0.6f && head != null;
        if (!show)
        {
            if (phone != null && phone.activeSelf) phone.SetActive(false);
            return;
        }
        if (phone == null) phone = MakePhone();
        if (!phone.activeSelf) phone.SetActive(true);
        PhonePose(out Vector3 phoneAt, out Quaternion facing);
        // Long side from the ear toward the mouth (down and forward), flat against the cheek.
        phone.transform.SetPositionAndRotation(phoneAt, facing * Quaternion.Euler(-35f, 0f, 0f));
    }

    GameObject MakePhone()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "Call Phone";
        Destroy(go.GetComponent<Collider>());
        go.transform.localScale = new Vector3(0.012f, 0.15f, 0.072f);   // thin across, long down the face, wide forward
        var r = go.GetComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (phoneMaterial == null) phoneMaterial = Resources.Load<Material>("PhoneProp");
        if (phoneMaterial != null) r.sharedMaterial = phoneMaterial;
        return go;
    }
}
