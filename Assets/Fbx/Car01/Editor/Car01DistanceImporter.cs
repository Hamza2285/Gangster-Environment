using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

internal sealed class Car01DistanceImporter : AssetPostprocessor
{
    const string CloseModel = "Assets/Fbx/Car01/01_Optimized.fbx";
    const string DistanceModel = "Assets/Fbx/Car01/Car01_Distance.fbx";

    static long IndexCount(Mesh mesh)
    {
        long count = 0;
        for (int slot = 0; slot < mesh.subMeshCount; slot++)
            count += mesh.GetIndexCount(slot);
        return count;
    }

    void OnPostprocessModel(GameObject root)
    {
        string distancePath;
        if (assetPath == CloseModel)
            distancePath = DistanceModel;
        else if (assetPath == "Assets/Fbx/02.fbx")
            distancePath = "Assets/Fbx/Car02/Car02_Distance.fbx";
        else if (assetPath.EndsWith("/03.fbx", StringComparison.OrdinalIgnoreCase) &&
                 AssetDatabase.AssetPathToGUID(assetPath) == "9ed63742630ce5346855182df10c9b86")
            distancePath = AssetDatabase.GUIDToAssetPath("28d194ccbb3c4d7a96857b051aa0fe38");
        else if (AssetDatabase.AssetPathToGUID(assetPath) == "99a3cb38be795224b815bdfe896c65ff")
            distancePath = AssetDatabase.GUIDToAssetPath("d8d073b66e2749f29da57a80bacd1065");
        else if (AssetDatabase.AssetPathToGUID(assetPath) == "90d5859b697b74143b17ef5c176deb6a")
            distancePath = AssetDatabase.GUIDToAssetPath("cd5696cdc02d4667b69db8cf5e2f87b1");
        else
            return;

        context.DependsOnArtifact(distancePath);
        var distanceModel = AssetDatabase.LoadAssetAtPath<GameObject>(distancePath);
        if (!distanceModel)
            throw new InvalidOperationException("Could not import " + distancePath);

        var meshes = new Dictionary<string, MeshFilter>();
        foreach (var filter in distanceModel.GetComponentsInChildren<MeshFilter>(true))
            meshes.Add(filter.name, filter);

        var near = new List<Renderer>();
        var far = new List<Renderer>();
        foreach (var original in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var highMesh = original.GetComponent<MeshFilter>().sharedMesh;
            var distanceFilter = meshes[original.name];
            var lowMesh = distanceFilter.sharedMesh;
            if (IndexCount(lowMesh) >= IndexCount(highMesh))
                continue;
            if (lowMesh.subMeshCount != highMesh.subMeshCount)
                throw new InvalidOperationException("Material slots differ on " + original.name);

            var child = new GameObject(original.name + "_Distance");
            child.transform.SetParent(original.transform, false);
            child.layer = original.gameObject.layer;
            child.AddComponent<MeshFilter>().sharedMesh = lowMesh;
            var renderer = child.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = distanceFilter.GetComponent<MeshRenderer>().sharedMaterials;
            renderer.shadowCastingMode = original.shadowCastingMode;
            renderer.receiveShadows = original.receiveShadows;
            renderer.lightProbeUsage = original.lightProbeUsage;
            renderer.reflectionProbeUsage = original.reflectionProbeUsage;
            near.Add(original);
            far.Add(renderer);
        }
        if (near.Count == 0)
            throw new InvalidOperationException("No reduced meshes found for " + assetPath);

        var group = root.AddComponent<LODGroup>();
        group.SetLODs(new[] { new LOD(0.18f, near.ToArray()), new LOD(0f, far.ToArray()) });
        group.RecalculateBounds();
    }
}

