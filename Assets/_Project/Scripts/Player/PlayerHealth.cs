using System;
using Invector;
using Invector.vCharacterController;
using UnityEngine;

namespace OpenworldCrime.Player
{
    /// <summary>
    /// Thin wrapper around Invector's health (vThirdPersonController inherits vHealthController).
    /// It does NOT keep a second HP value - it only re-exposes Invector's health events as C# events
    /// so project systems (HUD, GameManager, missions) do not need to reference Invector directly.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlayerHealth : MonoBehaviour
    {
        [Header("Invector Reference")]
        [Tooltip("The Invector health owner. On the player this is the vThirdPersonController on the same GameObject.")]
        [SerializeField] private vHealthController healthController;

        private vThirdPersonController thirdPerson;
        private vThirdPersonInput input;

        /// <summary>Raised when health changes. Args: current health, max health.</summary>
        public event Action<float, float> OnHealthChanged;
        /// <summary>Raised when the player receives damage greater than zero.</summary>
        public event Action<vDamage> OnDamaged;
        /// <summary>Raised once when the player dies.</summary>
        public event Action OnDied;
        /// <summary>Raised when Invector resets the health (respawn/revive).</summary>
        public event Action OnHealthReset;

        public float CurrentHealth => healthController != null ? healthController.currentHealth : 0f;
        public float MaxHealth => healthController != null ? healthController.MaxHealth : 0f;
        public float HealthNormalized => MaxHealth > 0f ? CurrentHealth / MaxHealth : 0f;
        public bool IsDead => healthController == null || healthController.isDead;

        private void Awake()
        {
            if (healthController == null)
            {
                Debug.LogError($"[{nameof(PlayerHealth)}] Missing vHealthController reference on '{name}'. Assign the vThirdPersonController.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (healthController == null) return;
            healthController.onChangeHealth.AddListener(HandleHealthChanged);
            healthController.onReceiveDamage.AddListener(HandleDamaged);
            healthController.onDead.AddListener(HandleDead);
            healthController.onResetHealth.AddListener(HandleHealthReset);
        }

        private void Start()
        {
            thirdPerson = healthController as vThirdPersonController;
            input = GetComponent<vThirdPersonInput>();
        }

        // Invector's on-foot input moves the health and stamina bars; it is off in a vehicle, where the bars then stood still
        // while he was shot at. Here they go on.
        private void LateUpdate()
        {
            if (thirdPerson == null || input == null || input.enabled) return;
            vHUDController hud = vHUDController.instance;
            if (hud != null) hud.UpdateHUD(thirdPerson);
        }

        private void OnDisable()
        {
            if (healthController == null) return;
            healthController.onChangeHealth.RemoveListener(HandleHealthChanged);
            healthController.onReceiveDamage.RemoveListener(HandleDamaged);
            healthController.onDead.RemoveListener(HandleDead);
            healthController.onResetHealth.RemoveListener(HandleHealthReset);
        }

        /// <summary>Sets the health (at least 1, at most the maximum; ignored when dead). The story uses it for "your health is low".</summary>
        public void SetHealth(float value)
        {
            if (IsDead) return;
            healthController.ChangeHealth(Mathf.RoundToInt(Mathf.Clamp(value, 1f, MaxHealth)));
        }

        /// <summary>Heals the player by the given amount (ignored when dead).</summary>
        public void Heal(int amount)
        {
            if (IsDead || amount <= 0) return;
            healthController.AddHealth(amount);
        }

        private void HandleHealthChanged(float current)
        {
            OnHealthChanged?.Invoke(current, MaxHealth);
        }

        private void HandleDamaged(vDamage damage)
        {
            OnDamaged?.Invoke(damage);
        }

        private void HandleDead(GameObject deadObject)
        {
            OnDied?.Invoke();
        }

        private void HandleHealthReset()
        {
            OnHealthReset?.Invoke();
        }
    }
}
