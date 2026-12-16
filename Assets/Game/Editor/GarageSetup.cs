using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Game > Garages > Set Up Petrol Station Garages: puts the Garage model (the petrol station building with a working service
// bay) at every petrol station in the open scene, in place of the old building, and makes each one a repair garage:
// a collider for the new building, the old building's collider off, GarageRepairShop on the shutter, and a wrench map icon.
// Safe to run again: stations that already have a Garage are only checked.
public static class GarageSetup
{
    const string GaragePath = "Assets/Garage.fbx";
    const string WrenchPath = "Assets/Game/UI/MapIcons/MapIcon_Wrench.png";
    const string StationsPath = "env/Petrol pump";
    const string OldCollidersPath = "Environment Colliders/Petrol pump";
    const string ShutterName = "Object004";
    const string BuildingName = "fill_build";

    [MenuItem("Game/Garages/Set Up Petrol Station Garages")]
    public static void Run()
    {
        var log = new StringBuilder();
        var garageModel = AssetDatabase.LoadAssetAtPath<GameObject>(GaragePath);
        var stations = GameObject.Find(StationsPath);
        if (garageModel == null || stations == null)
        {
            Debug.LogError($"[GarageSetup] Missing {GaragePath} or the scene's '{StationsPath}'.");
            return;
        }
        Sprite wrench = ImportWrench();

        // 1. A Garage in place of every old station building still showing.
        var oldBuildings = new List<Transform>();
        foreach (Transform child in stations.transform)
            if (child.name.StartsWith(BuildingName) && child.gameObject.activeSelf) oldBuildings.Add(child);
        Transform modelBuilding = garageModel.transform.Find(BuildingName);
        foreach (var old in oldBuildings)
        {
            var garage = (GameObject)PrefabUtility.InstantiatePrefab(garageModel, stations.transform);
            Undo.RegisterCreatedObjectUndo(garage, "Garage");
            // Line the new building up with the old one (same model base, so the same pose).
            Quaternion rotation = old.rotation * Quaternion.Inverse(modelBuilding.localRotation);
            garage.transform.SetPositionAndRotation(old.position - rotation * modelBuilding.localPosition, rotation);
            garage.name = "Garage " + old.name.Replace(BuildingName, "").Trim();
            Undo.RecordObject(old.gameObject, "Garage");
            old.gameObject.SetActive(false);
            log.AppendLine($"Garage placed over {old.name} at {old.position}");
        }

        // 2. The old buildings' colliders off: the new building has its own (with the open bay).
        var oldColliders = GameObject.Find(OldCollidersPath);
        if (oldColliders != null)
            foreach (Transform child in oldColliders.transform)
                if (child.name.StartsWith(BuildingName) && child.gameObject.activeSelf)
                {
                    Undo.RecordObject(child.gameObject, "Garage");
                    child.gameObject.SetActive(false);
                    log.AppendLine($"Old collider {child.name} off");
                }

        // 3. Every Garage: collider, repair shop, map icon.
        foreach (Transform child in stations.transform)
        {
            if (PrefabUtility.GetCorrespondingObjectFromOriginalSource(child.gameObject) != garageModel && !child.name.StartsWith("Garage")) continue;
            Transform building = child.Find(BuildingName);
            Transform shutter = child.Find(ShutterName);
            if (building == null || shutter == null) { log.AppendLine($"{child.name}: no building or shutter, skipped"); continue; }

            if (building.GetComponent<MeshCollider>() == null) Undo.AddComponent<MeshCollider>(building.gameObject);
            GameObjectUtility.SetStaticEditorFlags(shutter.gameObject, 0);   // it moves

            var shop = child.GetComponent<GarageRepairShop>();
            if (shop == null) shop = Undo.AddComponent<GarageRepairShop>(child.gameObject);
            Undo.RecordObject(shop, "Garage");
            shop.shutter = shutter;
            shop.building = building.GetComponent<Renderer>();
            shop.wrenchSprite = wrench;

            Transform iconHolder = child.Find("Garage Map Icon");
            if (iconHolder == null)
            {
                var go = new GameObject("Garage Map Icon");
                Undo.RegisterCreatedObjectUndo(go, "Garage");
                go.transform.SetParent(child, false);
                iconHolder = go.transform;
            }
            iconHolder.position = shutter.GetComponent<Renderer>().bounds.center;
            var icon = iconHolder.GetComponent<MapIcon>();
            if (icon == null) icon = Undo.AddComponent<MapIcon>(iconHolder.gameObject);
            Undo.RecordObject(icon, "Garage");
            icon.icon = wrench;
            icon.label = "Garage";
            icon.tint = Color.white;
            icon.size = 36f;
            log.AppendLine($"{child.name}: repair garage ready");
        }

        EditorSceneManager.MarkSceneDirty(stations.scene);
        Debug.Log("[GarageSetup]\n" + log);
    }

    static Sprite ImportWrench()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(WrenchPath);
        if (importer != null && (importer.textureType != TextureImporterType.Sprite || importer.mipmapEnabled || !importer.alphaIsTransparency))
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(WrenchPath);
    }
}
