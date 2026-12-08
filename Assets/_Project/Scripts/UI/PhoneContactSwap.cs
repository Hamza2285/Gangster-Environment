using OpenworldCrime.Player;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI
{
    /// <summary>
    /// The phone's contact is the other playable character: Jason's phone lists Mia, Mia's phone lists Jason. Hamza's PhoneUI
    /// builds one contact (its <c>Mia</c> entry) when it is made; whenever a character becomes the played one
    /// (<see cref="InvectorGamePlayer.OnPlayerActivated"/>) this points that entry at the other character - name, number,
    /// picture - and updates its row on the Contacts screen. The call screen, the busy line and incoming calls read the same
    /// entry, so they follow. PhoneUI itself is not changed.
    /// Added at run time by <see cref="OpenworldCrime.Gameplay.GameplayRuntimeAddons"/>; not a Singleton, no Update.
    /// </summary>
    [DisallowMultipleComponent]
    public class PhoneContactSwap : MonoBehaviour
    {
        [Tooltip("PlayableCharacter id of Mia (her phone shows the other character).")]
        [SerializeField] private string miaId = "girl";
        [Tooltip("PlayableCharacter id of Jason, the contact shown on Mia's phone.")]
        [SerializeField] private string jasonId = "jason";
        [SerializeField] private string jasonNumber = "305-555-0192";

        private PhoneUI phone;
        private string miaName, miaNumber;
        private Sprite miaPortrait;
        private Text rowName, rowNumber;
        private Image rowPicture;
        private PlayableCharacter jason;
        private bool captured;

        private void OnEnable() => InvectorGamePlayer.OnPlayerActivated += HandlePlayerActivated;

        private void OnDisable() => InvectorGamePlayer.OnPlayerActivated -= HandlePlayerActivated;

        // The phone is made when the scene has loaded: the first look happens once everything has woken up.
        private void Start() => Refresh(PlayableCharacter.Current);

        private void HandlePlayerActivated(InvectorGamePlayer player) => Refresh(player != null ? player.GetComponent<PlayableCharacter>() : null);

        private void Refresh(PlayableCharacter current)
        {
            if (current == null || !Capture()) return;
            PhoneUI.Contact contact = phone.Mia;
            bool playingMia = current.id == miaId;
            if (playingMia && jason == null) jason = FindCharacter(jasonId);
            string name = playingMia ? (jason != null ? jason.displayName : "Jason") : miaName;
            if (contact.name == name) return;
            contact.name = name;
            contact.number = playingMia ? jasonNumber : miaNumber;
            contact.portrait = playingMia ? (jason != null ? jason.portrait : null) : miaPortrait;

            if (rowName != null)
            {
                rowName.text = contact.name;
                rowName.transform.parent.name = contact.name;
            }
            if (rowNumber != null) rowNumber.text = contact.number;
            if (rowPicture != null) rowPicture.sprite = contact.portrait != null ? contact.portrait : PhoneArt.Person;
        }

        // Remembers Mia's own entry and finds her row on the Contacts screen (built once by PhoneUI): done on first use.
        private bool Capture()
        {
            if (captured) return phone != null;
            phone = PhoneUI.Instance;
            if (phone == null || phone.Mia == null) return false;
            captured = true;
            miaName = phone.Mia.name;
            miaNumber = phone.Mia.number;
            miaPortrait = phone.Mia.portrait;
            foreach (Text t in phone.GetComponentsInChildren<Text>(true))
            {
                if (t.name != "Name" || t.text != miaName) continue;
                Transform row = t.transform.parent;
                Transform number = row.Find("Number");
                if (number == null) continue;
                rowName = t;
                rowNumber = number.GetComponent<Text>();
                Transform picture = row.Find("Portrait/Picture");
                rowPicture = picture != null ? picture.GetComponent<Image>() : null;
                break;
            }
            if (rowName == null) Debug.LogWarning($"[{nameof(PhoneContactSwap)}] No contact row for '{miaName}' on the phone; only calls will show the swapped contact.", this);
            return true;
        }

        private static PlayableCharacter FindCharacter(string id)
        {
            foreach (PlayableCharacter c in Resources.FindObjectsOfTypeAll<PlayableCharacter>())
                if (c != null && c.gameObject.scene.IsValid() && c.id == id) return c;
            return null;
        }
    }
}
