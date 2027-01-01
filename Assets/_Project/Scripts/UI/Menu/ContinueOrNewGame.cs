using System;
using OpenworldCrime.Story;
using UnityEngine;
using UnityEngine.UI;

namespace OpenworldCrime.UI.Menu
{
    /// <summary>
    /// The main menu for a player who has played before: CONTINUE and NEW GAME where the start button is for a new player. NEW
    /// GAME asks first (it erases the progress). Built by <see cref="MainMenuController"/> from the menu's own parts (the start
    /// button's place, the quit window) with the button art in Resources/UI/Menu, cut from sprite-sheet-n.png.
    /// </summary>
    public class ContinueOrNewGame : MonoBehaviour
    {
        private const string Art = "UI/Menu/";
        private const float ButtonWidth = 440f, ButtonHeight = 104f, Gap = 36f;

        private Button[] buttons;
        private GameObject confirm;

        /// <summary>
        /// Shows the two buttons in place of <paramref name="start"/>. <paramref name="window"/> is a panel with a title, a Close
        /// and a Yes button to copy for the question, <paramref name="textSource"/> one with a body text.
        /// </summary>
        public static ContinueOrNewGame Build(Button start, GameObject window, GameObject textSource, Action closePanels, Action enter)
        {
            var place = (RectTransform)start.transform;
            var row = (RectTransform)new GameObject("Continue Or New Game", typeof(RectTransform)).transform;
            row.SetParent(place.parent, false);
            row.SetSiblingIndex(place.GetSiblingIndex());
            row.anchorMin = place.anchorMin;
            row.anchorMax = place.anchorMax;
            row.pivot = place.pivot;
            row.anchoredPosition = place.anchoredPosition;
            row.sizeDelta = new Vector2(ButtonWidth * 2f + Gap, ButtonHeight);

            var choice = row.gameObject.AddComponent<ContinueOrNewGame>();
            Text style = window.GetComponentInChildren<Text>(true);
            float x = (ButtonWidth + Gap) * 0.5f;
            Button goOn = MakeButton("Continue Button", row, "CONTINUE", "ButtonPink", new Vector2(-x, 0f), style.font);
            Button fresh = MakeButton("New Game Button", row, "NEW GAME", "ButtonDark", new Vector2(x, 0f), style.font);
            choice.buttons = new[] { goOn, fresh };
            choice.confirm = choice.MakeQuestion(window, textSource, () => { NewGame.Reset(); StoryLaunchRouter.Route(row.gameObject.scene); enter(); });

            goOn.onClick.AddListener(() => enter());
            fresh.onClick.AddListener(() => { closePanels(); choice.confirm.SetActive(true); });
            start.gameObject.SetActive(false);
            return choice;
        }

        public void CloseQuestion()
        {
            if (confirm != null) confirm.SetActive(false);
        }

        public void SetInteractable(bool on)
        {
            foreach (Button button in buttons) button.interactable = on;
        }

        private GameObject MakeQuestion(GameObject window, GameObject textSource, Action yes)
        {
            GameObject panel = Instantiate(window, window.transform.parent);
            panel.name = "New Game Panel";
            panel.SetActive(false);
            Transform box = panel.transform.Find("Window");
            box.Find("Title").GetComponent<Text>().text = "START A NEW GAME?";
            Transform body = Instantiate(textSource.transform.Find("Window/Body"), box);
            body.name = "Body";
            body.GetComponent<Text>().text = "Your missions, money, weapons, cars and clothes will be erased. This cannot be undone.";
            Listen(box.Find("Close Button"), CloseQuestion);
            Listen(box.Find("Yes Button"), () => { CloseQuestion(); yes(); });
            return panel;
        }

        private static void Listen(Transform target, Action action)
        {
            var button = target.GetComponent<Button>();
            button.onClick = new Button.ButtonClickedEvent();   // the copy starts without the original's listeners
            button.onClick.AddListener(() => action());
        }

        private static Button MakeButton(string name, Transform parent, string label, string art, Vector2 position, Font font)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(UIPressFeedback));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(ButtonWidth, ButtonHeight);
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.sprite = Resources.Load<Sprite>(Art + art);
            image.type = Image.Type.Sliced;
            if (image.sprite == null) image.color = new Color(0.1f, 0.05f, 0.12f, 0.9f);
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;

            var text = new GameObject("Label", typeof(RectTransform)).AddComponent<Text>();
            text.rectTransform.SetParent(rect, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            text.font = font;
            text.fontSize = 60;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            text.text = label;
            return button;
        }
    }
}
