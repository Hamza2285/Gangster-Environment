using UnityEngine;

namespace OpenworldCrime
{
    // Tuck the waves inside the cap without swapping the hair material or changing the rig.
    [ExecuteAlways, DisallowMultipleComponent, DefaultExecutionOrder(185)]
    [AddComponentMenu("Character/Jason Hair Cap Fit")]
    public sealed class JasonHairCapFit : MonoBehaviour
    {
        [HideInInspector] public SkinnedMeshRenderer hair;
        [HideInInspector] public Renderer cap;
        [HideInInspector] public SkinnedMeshRenderer classicHair;
        [HideInInspector] public SkinnedMeshRenderer classicScalp;
        public enum HairStyle { Wavy, Classic, None }
        public bool HasClassic => classicHair && classicScalp;
        public HairStyle CurrentStyle => hair && hair.gameObject.activeSelf ? HairStyle.Wavy :
            classicHair && classicHair.gameObject.activeSelf ? HairStyle.Classic : HairStyle.None;

        public void SetStyle(HairStyle style)
        {
            if (!hair || !HasClassic) return;
            hair.gameObject.SetActive(style == HairStyle.Wavy);
            classicHair.gameObject.SetActive(style == HairStyle.Classic);
            classicScalp.gameObject.SetActive(style == HairStyle.Classic);
            Sync();
        }
        Mesh previous;
        int channel = -1;

        void OnEnable() => Sync();
        void LateUpdate() => Sync();

        public void Sync()
        {
            if (!hair || !hair.sharedMesh) return;
            if (hair.sharedMesh != previous)
            {
                previous = hair.sharedMesh;
                channel = previous.GetBlendShapeIndex("Jason_Cap");
            }
            if (channel < 0) return;
            float target = cap && cap.enabled && cap.gameObject.activeInHierarchy ? 100f : 0f;
            if (hair.GetBlendShapeWeight(channel) != target)
                hair.SetBlendShapeWeight(channel, target);
        }
    }
}
