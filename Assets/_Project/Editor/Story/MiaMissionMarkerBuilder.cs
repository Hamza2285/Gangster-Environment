using OpenworldCrime.Story.Missions;
using OpenworldCrime.UI;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.Story.EditorTools
{
    /// <summary>
    /// Builds Resources/Story/MiaMissionMarker.prefab: Mia's place (MiaMissionMarker) on a pavement by a road, with a copy of the
    /// "emilioMission" marker made pink and the pink "M" badge (Art/Story/Missions/BlipMiaMission.png) as its map blip.
    /// Rerunnable. Tools > OpenworldCrime > Story > Build Mia Mission Marker.
    /// </summary>
    public static class MiaMissionMarkerBuilder
    {
        private const string PrefabPath = "Assets/_Project/Resources/Story/MiaMissionMarker.prefab";
        private const string SourceMarker = "Assets/_Project/Prefabs/Story/Missions/emilioMission.prefab";
        private const string Badge = "Assets/_Project/Art/Story/Missions/BlipMiaMission.png";
        private const string EmBadge = "Assets/_Project/Art/Story/Missions/BlipEmilioMission.png";
        private const string Materials = "Assets/_Project/Materials/Effects/Missions/";
        private static readonly Vector3 Spot = new Vector3(526.5f, 27.7f, 176.6f);   // a pavement by a road, ~180 m from the "EM" marker
        private static readonly Color Pink = new Color(0.95f, 0.25f, 0.65f, 1f);

        [MenuItem("Tools/OpenworldCrime/Story/Build Mia Mission Marker")]
        public static void Build() => Debug.Log(Run());

        public static string Run()
        {
            // The badge: imported like the "EM" one.
            var em = (TextureImporter)AssetImporter.GetAtPath(EmBadge);
            var mia = (TextureImporter)AssetImporter.GetAtPath(Badge);
            if (em == null || mia == null) return "[MiaMissionMarkerBuilder] badge textures missing";
            var settings = new TextureImporterSettings();
            em.ReadTextureSettings(settings);
            mia.SetTextureSettings(settings);
            mia.textureType = em.textureType;
            mia.spriteImportMode = em.spriteImportMode;
            mia.alphaIsTransparency = true;
            mia.mipmapEnabled = em.mipmapEnabled;
            mia.SaveAndReimport();
            Sprite badge = AssetDatabase.LoadAssetAtPath<Sprite>(Badge);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(SourceMarker);
            if (badge == null || source == null) return "[MiaMissionMarkerBuilder] badge sprite or emilioMission prefab missing";

            var root = new GameObject("MiaMissionMarker");
            root.transform.position = Spot;
            var marker = (GameObject)PrefabUtility.InstantiatePrefab(source);
            PrefabUtility.UnpackPrefabInstance(marker, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            marker.name = "Marker";
            marker.transform.SetParent(root.transform, false);
            marker.transform.localPosition = Vector3.zero;
            foreach (var r in marker.GetComponentsInChildren<MeshRenderer>(true))
            {
                var pink = AssetDatabase.LoadAssetAtPath<Material>(Materials + "M_PaintSpray_Marker" + r.name + ".mat");
                if (pink != null) r.sharedMaterial = pink;
            }
            var blip = marker.GetComponent<MapBlip>();
            if (blip != null)
            {
                var so = new SerializedObject(blip);
                so.FindProperty("backgroundSprite").objectReferenceValue = badge;
                so.FindProperty("iconColour").colorValue = Pink;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            var component = root.AddComponent<MiaMissionMarker>();
            var cso = new SerializedObject(component);
            cso.FindProperty("marker").objectReferenceValue = marker;
            cso.ApplyModifiedPropertiesWithoutUndo();
            marker.SetActive(false);

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return "[MiaMissionMarkerBuilder] saved " + PrefabPath;
        }
    }
}
