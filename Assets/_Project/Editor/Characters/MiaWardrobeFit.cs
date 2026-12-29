using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using OpenworldCrime.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Lets the new Mia (Mia_Street.prefab, built by <see cref="MiaModelSetup"/>) wear the clothing store's items, which were
    /// made for the old model in Player_Girl.prefab. Builds Mia_Wardrobe.prefab: the new head and skeleton, with the old body,
    /// clothes and hairstyles reshaped to them, and points the PlayerModel_Girl profile at it.
    ///
    /// Body and clothes go through one smooth reshape of space (old joints and girths onto the new ones), so a garment stays
    /// outside the skin it was made for. The body's neck edge is then closed onto the new head's, sharing its weights and
    /// normals, and the skin is tinted to the new face. Hairstyles are only scaled and moved onto the new skull.
    /// Part names stay the store's own. The new model's street outfit (denim jacket, ripped jeans, boots, long hair) is put on
    /// sale as well: its parts are kept as "Street ...", and every top brings the skin it was made over (the old torso, or the
    /// street outfit's own), so any top goes with any bottoms. Only reads the two source prefabs; safe to run again,
    /// and has to be run again after Set Up Mia Model (that one points the profile back at Mia_Street).
    /// </summary>
    public static class MiaWardrobeFit
    {
        public const string PrefabPath = MiaModelSetup.Folder + "/Mia_Wardrobe.prefab";
        private const string MeshFolder = MiaModelSetup.Folder + "/WardrobeMeshes";
        private const string SkinMaterialPath = MiaModelSetup.Folder + "/Materials/Mia_WardrobeSkin.mat";

        private static readonly string[] SkinParts = { "Body", "arm body", "Legs" };
        private static readonly string[] HairParts = { "Hair", "Hair001", "Hair002", "Hair004", "Hair005" };
        private static readonly string[] Clothes =
        {
            "Shirt", "Shirt1", "Shirt2", "Tops", "Tops001", "Tops004",
            "Bottoms", "Bottoms007", "Bottoms008", "Bottoms009", "Bottoms010", "Bottoms011",
            "Shoes006", "Shoes002", "Shoes0061", "Shoes008", "Shoes001", "Shoes 003",
        };
        private const string CatalogPath = "Assets/Game/Shop/Mia Clothing Catalog.asset";
        private const string Torso = "Body", Arms = "arm body", Ankles = "Ankles"; // the ankles go with every bottoms but the long street jeans
        private const string TopSkin = "Street Top Skin", LegSkin = "Street Leg Skin";
        // Part of Mia_Street -> its name here.
        private static readonly Dictionary<string, string> StreetParts = new Dictionary<string, string>
        {
            { "Jacket", "Street Jacket" }, { "Jeans", "Street Jeans" }, { "Boots", "Street Boots" }, { "Hair", "Street Hair" }, { "Scalp", "Street Scalp" },
        };
        private static readonly string[] Skirts = { "Bottoms", "Bottoms009" };
        // Worn when no wardrobe dresses her (the store's free starters).
        private static readonly string[] WornParts = { "Body", "arm body", Ankles, "Legs", "Shirt", "Bottoms007", "Shoes006", "Hair002" };

        // New girth / old girth.
        private const float ChestWidth = 0.87f, WaistWidth = 0.92f, HipWidth = 1f, TorsoDepth = 0.95f, LimbGirth = 0.96f;
        private const float CollarRise = 1f, CollarWidth = 0.88f;
        private const float LegGap = 0.012f, SkirtGap = 0.07f;
        private const float Room = 0.007f;          // between a garment and what is worn under it
        private const float MostRoom = 0.035f;      // never let out by more
        private const float NeckRoom = 0.028f, NeckBlend = 0.06f;      // how far below the neck edge the join is spread, metres
        private const float HairRoom = 1.04f;       // the hair is this much wider than an exact fit
        // Average skin colour of the new neck over that of the old body (sRGB), sampled from the two textures.
        private static readonly Color SkinTint = new Color(1.027f, 1.151f, 1.256f, 1f);

        [MenuItem("Tools/OpenworldCrime/Characters/Fit Store Clothes To Mia")]
        public static void Run() => Debug.Log(Fit());

        public static string Fit()
        {
            var log = new StringBuilder("[MiaWardrobeFit]\n");
            var oldPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MiaModelSetup.PlayerPrefabPath);
            var newPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MiaModelSetup.OutfitPrefabPath);
            var profile = AssetDatabase.LoadAssetAtPath<PlayerModelProfile>(MiaModelSetup.ProfilePath);
            var avatar = AssetDatabase.LoadAssetAtPath<Avatar>(MiaModelSetup.AvatarPath);
            if (oldPrefab == null || newPrefab == null || profile == null || avatar == null) return log.Append("  stopped: run Set Up Mia Model first").ToString();
            JasonModelSetup.EnsureFolder(MeshFolder);

            Scene scene = EditorSceneManager.NewPreviewScene();
            var holder = new GameObject("Holder");
            holder.SetActive(false); // nothing on the player prefab may wake up
            SceneManager.MoveGameObjectToScene(holder, scene);
            try
            {
                GameObject oldMia = Object.Instantiate(oldPrefab, holder.transform);
                GameObject mia = Object.Instantiate(newPrefab, holder.transform);
                mia.name = "Mia_Wardrobe";
                Dictionary<string, Transform> bones = ByName(mia.transform);
                Dictionary<string, SkinnedMeshRenderer> oldParts = Parts(oldMia), newParts = Parts(mia);

                // Old Mia in the new skeleton's rest pose: same bone rotations, her own joint positions.
                Dictionary<string, Transform> oldBones = SkinBones(oldParts);
                foreach (KeyValuePair<string, Transform> b in oldBones)
                    if (bones.TryGetValue(b.Key, out Transform t)) b.Value.localRotation = t.localRotation;
                    else return log.Append($"  stopped: the new skeleton has no bone '{b.Key}'").ToString();

                Matrix4x4 toOld = oldMia.transform.worldToLocalMatrix, toNew = mia.transform.worldToLocalMatrix;
                Vector3 Old(string bone) => toOld.MultiplyPoint3x4(oldBones["mixamorig:" + bone].position);
                Vector3 New(string bone) => toNew.MultiplyPoint3x4(bones["mixamorig:" + bone].position);

                Baked head = Bake(newParts["Head"], toNew), oldHead = Bake(oldParts["Head"], toOld);
                List<int> neck = NeckEdge(head);
                Baked body = Bake(oldParts["Body"], toOld);
                List<int> bodyNeck = NeckEdge(body);
                if (neck.Count < 8 || bodyNeck.Count < 8) return log.Append("  stopped: neck edges not found").ToString();

                Warp warp = BuildWarp(Old, New, body, bodyNeck);
                Material skin = SkinMaterial(oldParts["Body"].sharedMaterial);
                Transform hips = bones["mixamorig:Hips"];
                SkinnedMeshRenderer sample = newParts["Head"];

                // How far each neck edge point still is from the new head's edge, spread into the skin below it.
                var pull = new List<NeckPoint>();
                Vector3 centre = Centre(head, neck);
                foreach (int i in bodyNeck)
                {
                    Vector3 at = warp.Apply(body.vertices[i]);
                    pull.Add(OnEdge(head, neck, centre, at, body.vertices[i]));
                }

                var meshes = new List<Mesh>();
                var hidden = new List<string>();
                int triangles = 0;
                Mesh AddPart(string name, Baked part, Material material, bool worn)
                {
                    Mesh mesh = Build(name, part, bones, toNew, out Transform[] partBones);
                    AssetDatabase.CreateAsset(mesh, $"{MeshFolder}/Mia_{name.Replace(' ', '_')}.asset");
                    meshes.Add(mesh);
                    triangles += part.triangles.Length / 3;
                    var go = new GameObject(name);
                    go.transform.SetParent(mia.transform, false);
                    var r = go.AddComponent<SkinnedMeshRenderer>();
                    r.sharedMesh = mesh;
                    r.sharedMaterial = material;
                    r.bones = partBones;
                    r.rootBone = hips;
                    r.localBounds = sample.localBounds;
                    r.updateWhenOffscreen = false;
                    go.SetActive(worn);
                    hidden.Add(name);
                    return mesh;
                }

                List<Baked> torso = new List<Baked>(), bottoms = new List<Baked>();
                // The street outfit, off until bought.
                foreach (KeyValuePair<string, string> street in StreetParts)
                {
                    if (!newParts.TryGetValue(street.Key, out SkinnedMeshRenderer part)) return log.Append($"  stopped: Mia_Street has no part '{street.Key}'").ToString();
                    if (street.Key == "Jacket" || street.Key == "Jeans") continue; // made roomier below
                    part.gameObject.name = street.Value;
                    part.gameObject.SetActive(false);
                    hidden.Add(street.Value);
                    newParts.Remove(street.Key);
                }
                if (!newParts.TryGetValue("Skin", out SkinnedMeshRenderer streetSkin)) return log.Append("  stopped: Mia_Street has no part 'Skin'").ToString();
                Baked under = Bake(streetSkin, toNew);
                const float waist = 0.96f; // between the skin of the jacket and that of the jeans
                AddPart(TopSkin, Cut(under, y => y >= waist), streetSkin.sharedMaterial, false);
                AddPart(LegSkin, Cut(under, y => y < waist), streetSkin.sharedMaterial, false);
                Object.DestroyImmediate(streetSkin.gameObject);
                newParts.Remove("Skin");

                foreach (string name in SkinParts.Concat(Clothes).Concat(HairParts))
                {
                    if (!oldParts.TryGetValue(name, out SkinnedMeshRenderer source)) return log.Append($"  stopped: Player_Girl has no part '{name}'").ToString();
                    Baked part = name == "Body" ? body : Bake(source, toOld);
                    bool isHair = HairParts.Contains(name), isSkin = SkinParts.Contains(name);
                    if (isHair) FitHair(part, oldHead, Bake(oldParts["Eyes"], toOld), head, Bake(newParts["Eyes"], toNew));
                    else
                    {
                        Vector3[] before = (Vector3[])part.vertices.Clone();
                        warp.between = Skirts.Contains(name) ? SkirtGap : LegGap;
                        warp.Apply(part);
                        CloseNeck(part, before, pull, isSkin); // collars and straps go with the skin under them
                    }

                    Material material = isSkin ? skin : source.sharedMaterial;
                    if (name == Torso)
                    {
                        const float knee = 0.45f; // the body mesh is the torso, the hands and the ankles
                        AddPart(Ankles, Cut(part, y => y < knee), material, true);
                        part = Cut(part, y => y >= knee);
                    }
                    AddPart(name, part, material, WornParts.Contains(name));
                    if (name == Torso) torso.Add(part);
                    if (name.StartsWith("Bottoms")) bottoms.Add(part);
                }

                // The street jeans go over the old torso's skin and the street jacket over every waistband; both were made for
                // slimmer things, so they are let out where something would come through.
                Baked jeans = Bake(newParts["Jeans"], toNew), jacket = Bake(newParts["Jacket"], toNew);
                float letOut = LetOut(jeans, torso, 0.87f, 1.00f);
                bottoms.Add(jeans);
                float jacketOut = LetOut(jacket, bottoms, 0.87f, 1.03f);
                log.AppendLine($"  let out: jeans {letOut * 1000f:F0} mm, jacket {jacketOut * 1000f:F0} mm at most");
                AddPart(StreetParts["Jeans"], jeans, newParts["Jeans"].sharedMaterial, false);
                AddPart(StreetParts["Jacket"], jacket, newParts["Jacket"].sharedMaterial, false);
                foreach (string done in new[] { "Jeans", "Jacket" }) { Object.DestroyImmediate(newParts[done].gameObject); newParts.Remove(done); }

                mia.transform.SetParent(null, false);
                PrefabUtility.SaveAsPrefabAsset(mia, PrefabPath);
                Object.DestroyImmediate(mia);
                SaveOwn(meshes);
                foreach (Mesh mesh in meshes)
                {
                    var serialized = new SerializedObject(mesh);
                    serialized.FindProperty("m_IsReadable").boolValue = false; // not kept in memory twice in the build
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(mesh);
                }
                SaveOwn(meshes);
                AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);

                profile.EditorSetup(profile.CharacterId, AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath), avatar, hidden.ToArray());
                EditorUtility.SetDirty(profile);
                AssetDatabase.SaveAssetIfDirty(profile);
                log.AppendLine(StockStore());
                log.AppendLine($"  {PrefabPath}: {meshes.Count} fitted parts, {triangles} triangles in all, neck edge {bodyNeck.Count} onto {neck.Count} points, " +
                               $"largest gap closed {pull.Max(p => p.move.magnitude) * 1000f:F0} mm; profile valid {profile.IsValid}");
                return log.ToString();
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        // ------------------------------------------------------------------ store

        // Only what this tool made: other assets may hold unsaved changes that are not ours to write.
        private static void SaveOwn(List<Mesh> meshes)
        {
            foreach (Mesh mesh in meshes) AssetDatabase.SaveAssetIfDirty(mesh);
            var skin = AssetDatabase.LoadAssetAtPath<Material>(SkinMaterialPath);
            if (skin != null) AssetDatabase.SaveAssetIfDirty(skin);
        }

        private static ClothingCatalog.Item Street(string id, string name, int price, string description, params string[] parts) =>
            new ClothingCatalog.Item { id = id, displayName = name, price = price, description = description, parts = parts };

        // Puts the street outfit on sale (prices already changed in the catalog are kept) and gives every top its skin.
        private static string StockStore()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ClothingCatalog>(CatalogPath);
            if (catalog == null) return $"  store: {CatalogPath} not found; run Game/Build Mia Clothing Catalog, then this again";
            var added = new List<string>();
            var fresh = new List<(string category, ClothingCatalog.Item item)>
            {
                ("tops", Street("mia_top_denim_jacket", "Denim Jacket", 1200, "Hooded denim jacket, zipped up.", "Street Jacket", TopSkin)),
                ("bottoms", Street("mia_bottom_ripped_jeans", "Ripped Jeans", 800, "Skinny blue jeans, ripped at the thigh.", "Street Jeans", LegSkin)),
                ("shoes", Street("mia_shoes_tan_boots", "Tan Lace-Up Boots", 750, "Sturdy tan lace-up boots.", "Street Boots")),
                ("hair", Street("mia_hair_long_brown", "Long Brown", 300, "Long brown hair with a fringe.", "Street Hair", "Street Scalp")),
            };
            foreach ((string id, ClothingCatalog.Item item) in fresh)
            {
                ClothingCatalog.Category category = catalog.FindCategory(id);
                if (category == null) return $"  store: the catalog has no category '{id}'";
                ClothingCatalog.Item have = catalog.FindItem(category, item.id);
                if (have != null) { have.parts = item.parts; continue; }
                category.items = category.items.Append(item).ToArray();
                added.Add(item.displayName);
            }
            foreach (ClothingCatalog.Item top in catalog.FindCategory("tops").items)
                if (!top.parts.Contains(TopSkin))
                    top.parts = top.parts.Where(p => p != Torso && p != Arms).Concat(new[] { Torso, Arms }).ToArray();

            foreach (ClothingCatalog.Item bottom in catalog.FindCategory("bottoms").items)
                if (!bottom.parts.Contains(LegSkin) && !bottom.parts.Contains(Ankles)) bottom.parts = bottom.parts.Append(Ankles).ToArray();

            int icons = RenderStreetIcons(catalog, fresh.Select(f => f.item.id).ToArray());
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(catalog);
            return $"  store: {catalog.categories.Sum(c => c.items.Length)} items, added {(added.Count > 0 ? string.Join(", ", added) : "none")}, {icons} thumbnails";
        }

        // Same pictures as the rest of the store's; framed on the garment alone.
        private static int RenderStreetIcons(ClothingCatalog catalog, string[] ids)
        {
            var temporary = ScriptableObject.CreateInstance<ClothingCatalog>();
            temporary.categories = catalog.categories.Select(c => new ClothingCatalog.Category
            {
                id = c.id, displayName = c.displayName, focus = c.focus,
                items = c.items.Where(i => ids.Contains(i.id)).Select(i => new ClothingCatalog.Item { id = i.id, displayName = i.displayName, parts = new[] { i.parts[0] } }).ToArray(),
            }).ToArray();
            GameObject model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            model.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                // Tight bounds to frame by (the game's are roomy, for culling).
                foreach (SkinnedMeshRenderer r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var box = new Bounds();
                    Vector3[] points = Bake(r, r.rootBone.worldToLocalMatrix).vertices;
                    for (int i = 0; i < points.Length; i++) if (i == 0) box = new Bounds(points[0], Vector3.zero); else box.Encapsulate(points[i]);
                    r.localBounds = box;
                }
                int made = ClothingStoreSetup.RenderMiaIcons(temporary, model.transform, new[] { "Head", "Eyes", "Teeth", "Lashes", TopSkin, LegSkin, "Street Scalp" });
                foreach (ClothingCatalog.Category c in temporary.categories)
                    foreach (ClothingCatalog.Item i in c.items) catalog.FindItem(catalog.FindCategory(c.id), i.id).icon = i.icon;
                return made;
            }
            finally
            {
                Object.DestroyImmediate(model);
                Object.DestroyImmediate(temporary);
            }
        }

        // ------------------------------------------------------------------ parts in player space

        private sealed class Baked
        {
            public Vector3[] vertices;
            public Vector3[] normals;
            public Vector4[] tangents;
            public Dictionary<string, float>[] weights; // bone name -> weight
            public Vector2[] uv;
            public int[] triangles;
        }

        private struct NeckPoint
        {
            public Vector3 from;    // on the old body
            public Vector3 move;    // still to go after the reshape
            public Vector3 normal;  // of the new head there
            public Dictionary<string, float> weights;
        }

        private static Dictionary<string, Transform> ByName(Transform root)
        {
            var map = new Dictionary<string, Transform>();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (!map.ContainsKey(t.name)) map[t.name] = t;
            return map;
        }

        private static Dictionary<string, SkinnedMeshRenderer> Parts(GameObject root)
        {
            var map = new Dictionary<string, SkinnedMeshRenderer>();
            foreach (SkinnedMeshRenderer r in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.sharedMesh != null && r.sharedMesh.name != "vBow" && r.name != "vBow" && !map.ContainsKey(r.name)) map[r.name] = r;
            return map;
        }

        private static Dictionary<string, Transform> SkinBones(Dictionary<string, SkinnedMeshRenderer> parts)
        {
            var map = new Dictionary<string, Transform>();
            foreach (SkinnedMeshRenderer r in parts.Values)
                foreach (Transform b in r.bones)
                    if (b != null) map[b.name] = b;
            return map;
        }

        // The part as it stands in its rest pose, in the player's space.
        private static Baked Bake(SkinnedMeshRenderer r, Matrix4x4 toPlayer)
        {
            Mesh mesh = r.sharedMesh;
            Matrix4x4[] binds = mesh.bindposes;
            Transform[] bones = r.bones;
            var matrices = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) matrices[i] = toPlayer * bones[i].localToWorldMatrix * binds[i];
            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector4[] t = mesh.tangents;
            BoneWeight[] w = mesh.boneWeights;
            var baked = new Baked { vertices = new Vector3[v.Length], normals = new Vector3[v.Length], tangents = new Vector4[v.Length],
                                    weights = new Dictionary<string, float>[v.Length], uv = mesh.uv, triangles = mesh.triangles };
            for (int i = 0; i < v.Length; i++)
            {
                var own = new Dictionary<string, float>();
                Matrix4x4 m = Matrix4x4.zero;
                void Add(int bone, float weight)
                {
                    if (weight <= 0f) return;
                    for (int k = 0; k < 16; k++) m[k] += matrices[bone][k] * weight;
                    own.TryGetValue(bones[bone].name, out float have);
                    own[bones[bone].name] = have + weight;
                }
                Add(w[i].boneIndex0, w[i].weight0);
                Add(w[i].boneIndex1, w[i].weight1);
                Add(w[i].boneIndex2, w[i].weight2);
                Add(w[i].boneIndex3, w[i].weight3);
                baked.vertices[i] = m.MultiplyPoint3x4(v[i]);
                baked.normals[i] = n.Length > 0 ? m.MultiplyVector(n[i]).normalized : Vector3.up;
                Vector3 tangent = t.Length > 0 ? m.MultiplyVector(t[i]).normalized : Vector3.right;
                baked.tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, t.Length > 0 ? t[i].w : 1f);
                baked.weights[i] = own;
            }
            return baked;
        }

        // Moves the outer garment away from the middle of the body wherever the inner parts would come within Room of it, between
        // the two heights; spread smoothly around. Returns the largest move.
        private static float LetOut(Baked outer, List<Baked> inner, float bottom, float top)
        {
            var axis = new Vector2(0f, Centre(outer, Enumerable.Range(0, outer.vertices.Length).Where(i => Mathf.Abs(outer.vertices[i].y - (bottom + top) / 2f) < 0.05f).ToList()).z);
            var near = new List<int>(); // outer triangles in reach
            for (int i = 0; i < outer.triangles.Length; i += 3)
            {
                float low = Mathf.Min(outer.vertices[outer.triangles[i]].y, Mathf.Min(outer.vertices[outer.triangles[i + 1]].y, outer.vertices[outer.triangles[i + 2]].y));
                float high = Mathf.Max(outer.vertices[outer.triangles[i]].y, Mathf.Max(outer.vertices[outer.triangles[i + 1]].y, outer.vertices[outer.triangles[i + 2]].y));
                if (high > bottom - 0.02f && low < top + 0.02f) near.Add(i);
            }
            var needs = new List<(float angle, float y, float move)>();
            foreach (Baked part in inner)
                for (int i = 0; i < part.triangles.Length; i += 3)
                {
                    Vector3 a = part.vertices[part.triangles[i]], b = part.vertices[part.triangles[i + 1]], c = part.vertices[part.triangles[i + 2]];
                    foreach (Vector3 p in new[] { a, b, c, (a + b) / 2f, (b + c) / 2f, (c + a) / 2f, (a + b + c) / 3f })
                    {
                        if (p.y < bottom || p.y > top) continue;
                        var flat = new Vector3(p.x - axis.x, 0f, p.z - axis.y);
                        float reach = flat.magnitude;
                        if (reach < 0.03f) continue;
                        // Its outside in that direction (it has linings and seams further in, which do not show).
                        float hit = 0f;
                        var ray = new Ray(new Vector3(axis.x, p.y, axis.y), flat / reach);
                        foreach (int t in near)
                            if (Hit(ray, outer.vertices[outer.triangles[t]], outer.vertices[outer.triangles[t + 1]], outer.vertices[outer.triangles[t + 2]], out float d)) hit = Mathf.Max(hit, d);
                        if (hit > 0f && reach + Room > hit) needs.Add((Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, p.y, Mathf.Min(reach + Room - hit, MostRoom)));
                    }
                }
            float most = 0f;
            for (int i = 0; i < outer.vertices.Length; i++)
            {
                Vector3 v = outer.vertices[i];
                if (v.y < bottom - 0.08f || v.y > top + 0.08f) continue;
                var flat = new Vector3(v.x - axis.x, 0f, v.z - axis.y);
                float angle = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, move = 0f;
                foreach ((float angle, float y, float move) need in needs)
                {
                    float around = Mathf.InverseLerp(35f, 12f, Mathf.Abs(Mathf.DeltaAngle(angle, need.angle))), along = Mathf.InverseLerp(0.08f, 0.025f, Mathf.Abs(v.y - need.y));
                    move = Mathf.Max(move, need.move * Mathf.SmoothStep(0f, 1f, around) * Mathf.SmoothStep(0f, 1f, along));
                }
                outer.vertices[i] = v + flat.normalized * move;
                most = Mathf.Max(most, move);
            }
            return most;
        }

        private static bool Hit(Ray ray, Vector3 a, Vector3 b, Vector3 c, out float distance)
        {
            distance = 0f;
            Vector3 ab = b - a, ac = c - a, p = Vector3.Cross(ray.direction, ac);
            float det = Vector3.Dot(ab, p);
            if (Mathf.Abs(det) < 1e-10f) return false;
            Vector3 s = ray.origin - a, q = Vector3.Cross(s, ab);
            float u = Vector3.Dot(s, p) / det, v = Vector3.Dot(ray.direction, q) / det;
            if (u < 0f || v < 0f || u + v > 1f) return false;
            distance = Vector3.Dot(ac, q) / det;
            return distance > 0f;
        }

        // The triangles whose middle is at the wanted height, with only the points they use.
        private static Baked Cut(Baked part, Func<float, bool> keep)
        {
            var map = new Dictionary<int, int>();
            var from = new List<int>();
            var triangles = new List<int>();
            for (int i = 0; i < part.triangles.Length; i += 3)
            {
                float y = (part.vertices[part.triangles[i]].y + part.vertices[part.triangles[i + 1]].y + part.vertices[part.triangles[i + 2]].y) / 3f;
                if (!keep(y)) continue;
                for (int k = 0; k < 3; k++)
                {
                    int old = part.triangles[i + k];
                    if (!map.TryGetValue(old, out int now)) { map[old] = now = from.Count; from.Add(old); }
                    triangles.Add(now);
                }
            }
            T[] Pick<T>(T[] all) => from.Select(i => all[i]).ToArray();
            return new Baked { vertices = Pick(part.vertices), normals = Pick(part.normals), tangents = Pick(part.tangents), weights = Pick(part.weights),
                               uv = Pick(part.uv), triangles = triangles.ToArray() };
        }

        private static Mesh Build(string name, Baked part, Dictionary<string, Transform> bones, Matrix4x4 toPlayer, out Transform[] used)
        {
            var list = new List<Transform>();
            var index = new Dictionary<string, int>();
            var weights = new BoneWeight[part.vertices.Length];
            for (int i = 0; i < weights.Length; i++)
            {
                KeyValuePair<string, float>[] top = part.weights[i].OrderByDescending(p => p.Value).Take(4).ToArray();
                float sum = top.Sum(p => p.Value);
                var w = new BoneWeight();
                for (int k = 0; k < top.Length; k++)
                {
                    if (!index.TryGetValue(top[k].Key, out int bone))
                    {
                        index[top[k].Key] = bone = list.Count;
                        list.Add(bones[top[k].Key]);
                    }
                    float value = top[k].Value / sum;
                    if (k == 0) { w.boneIndex0 = bone; w.weight0 = value; }
                    else if (k == 1) { w.boneIndex1 = bone; w.weight1 = value; }
                    else if (k == 2) { w.boneIndex2 = bone; w.weight2 = value; }
                    else { w.boneIndex3 = bone; w.weight3 = value; }
                }
                weights[i] = w;
            }
            used = list.ToArray();
            var mesh = new Mesh { name = "Mia_" + name };
            mesh.vertices = part.vertices;
            mesh.normals = part.normals;
            mesh.tangents = part.tangents;
            mesh.uv = part.uv;
            mesh.boneWeights = weights;
            mesh.bindposes = list.Select(b => b.worldToLocalMatrix * toPlayer.inverse).ToArray();
            mesh.triangles = part.triangles;
            mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------ the reshape

        // Smooth interpolation (multiquadric + affine) through pairs of points.
        private sealed class Warp
        {
            private const double Softness = 0.05 * 0.05;
            private readonly List<Vector3> from = new List<Vector3>(), to = new List<Vector3>();
            private double[,] solution;

            public void Pin(Vector3 a, Vector3 b)
            {
                foreach (Vector3 f in from) if ((f - a).sqrMagnitude < 4e-6f) return;
                from.Add(a);
                to.Add(b);
            }

            private static double Kernel(Vector3 a, Vector3 b) => Math.Sqrt((a - b).sqrMagnitude + Softness);

            public void Solve()
            {
                int n = from.Count, size = n + 4;
                var m = new double[size, size + 3];
                for (int i = 0; i < n; i++)
                {
                    for (int j = 0; j < n; j++) m[i, j] = Kernel(from[i], from[j]);
                    m[i, i] -= 1e-4; // a touch of give, so close pins do not wrinkle the surface
                    double[] row = { 1, from[i].x, from[i].y, from[i].z };
                    for (int k = 0; k < 4; k++) m[i, n + k] = m[n + k, i] = row[k];
                    Vector3 d = to[i] - from[i];
                    m[i, size] = d.x; m[i, size + 1] = d.y; m[i, size + 2] = d.z;
                }
                for (int c = 0; c < size; c++)
                {
                    int pivot = c;
                    for (int r = c + 1; r < size; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[pivot, c])) pivot = r;
                    if (Math.Abs(m[pivot, c]) < 1e-12) throw new InvalidOperationException("Mia fit: the pins do not define a reshape");
                    if (pivot != c) for (int k = 0; k < size + 3; k++) (m[c, k], m[pivot, k]) = (m[pivot, k], m[c, k]);
                    for (int r = 0; r < size; r++)
                    {
                        if (r == c) continue;
                        double f = m[r, c] / m[c, c];
                        if (f != 0) for (int k = c; k < size + 3; k++) m[r, k] -= f * m[c, k];
                    }
                }
                solution = new double[size, 3];
                for (int i = 0; i < size; i++) for (int k = 0; k < 3; k++) solution[i, k] = m[i, size + k] / m[i, i];
            }

            // Legs: every height moves sideways with the bone inside it, each leg to its own side, so nothing changes shape.
            // Taken over from the torso's reshape between these two heights.
            public float legTop, legFull;
            public Vector3 hipShift, kneeShift, ankleShift;     // left leg; the right one mirrors it
            public float hipHeight, kneeHeight, ankleHeight;    // on the old skeleton
            public float between = LegGap;                      // width over which the shift changes side

            private Vector3 ApplyLeg(Vector3 p)
            {
                Vector3 shift = p.y > kneeHeight
                    ? Vector3.LerpUnclamped(kneeShift, hipShift, Mathf.Min(1.1f, Mathf.InverseLerp(kneeHeight, hipHeight, p.y)))
                    : Vector3.Lerp(ankleShift, kneeShift, Mathf.InverseLerp(ankleHeight, kneeHeight, p.y));
                shift.x *= -Mathf.Clamp(p.x / between, -1f, 1f);
                return p + shift;
            }

            public Vector3 Apply(Vector3 p)
            {
                float leg = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(legTop, legFull, p.y));
                if (leg >= 1f) return ApplyLeg(p);
                Vector3 torso = ApplyTorso(p);
                return leg <= 0f ? torso : Vector3.Lerp(torso, ApplyLeg(p), leg);
            }

            private Vector3 ApplyTorso(Vector3 p)
            {
                int n = from.Count;
                double x = 0, y = 0, z = 0;
                for (int i = 0; i < n + 4; i++)
                {
                    double w = i < n ? Kernel(p, from[i]) : i == n ? 1 : p[i - n - 1];
                    x += w * solution[i, 0]; y += w * solution[i, 1]; z += w * solution[i, 2];
                }
                return p + new Vector3((float)x, (float)y, (float)z);
            }

            public void Apply(Baked part)
            {
                const float h = 0.002f;
                for (int i = 0; i < part.vertices.Length; i++)
                {
                    Vector3 p = part.vertices[i], at = Apply(p);
                    var turn = Matrix4x4.identity;
                    turn.SetColumn(0, (Apply(p + Vector3.right * h) - at) / h);
                    turn.SetColumn(1, (Apply(p + Vector3.up * h) - at) / h);
                    turn.SetColumn(2, (Apply(p + Vector3.forward * h) - at) / h);
                    part.vertices[i] = at;
                    part.normals[i] = turn.inverse.transpose.MultiplyVector(part.normals[i]).normalized;
                    Vector4 t = part.tangents[i];
                    Vector3 tangent = turn.MultiplyVector(t).normalized;
                    part.tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, t.w);
                }
            }
        }

        private static Warp BuildWarp(Func<string, Vector3> Old, Func<string, Vector3> New, Baked body, List<int> bodyNeck)
        {
            var warp = new Warp();
            foreach (string bone in new[] { "Hips", "Spine", "Spine1", "Spine2" }) warp.Pin(Old(bone), New(bone));

            // Torso girth, measured on the old body's skin at a few heights.
            void Girth(float y, float newY, float width, float newMiddle)
            {
                float half = 0f, back = 0f, front = 0f;
                foreach (Vector3 v in body.vertices)
                    if (Mathf.Abs(v.y - y) < 0.02f && Mathf.Abs(v.x) < 0.15f)
                    { half = Mathf.Max(half, Mathf.Abs(v.x)); back = Mathf.Min(back, v.z); front = Mathf.Max(front, v.z); }
                if (half < 0.05f) half = 0.12f;
                if (front - back < 0.08f) { back = -0.1f; front = 0.1f; }
                float middle = (front + back) / 2f, depth = (front - back) / 2f;
                foreach (int side in new[] { -1, 1 })
                {
                    warp.Pin(new Vector3(side * half, y, middle), new Vector3(side * half * width, newY, newMiddle));
                    warp.Pin(new Vector3(0f, y, middle + side * depth), new Vector3(0f, newY, newMiddle + side * depth * TorsoDepth));
                }
            }
            Girth(0.91f, 0.915f, HipWidth, 0.0f);
            Girth(1.02f, 1.055f, WaistWidth, 0.008f);
            Girth(1.12f, 1.150f, WaistWidth, 0.008f);
            Girth(1.20f, 1.222f, ChestWidth, 0.004f);

            foreach (string side in new[] { "Left", "Right" })
            {
                foreach (string bone in new[] { "Shoulder", "Arm", "ForeArm", "Hand", "UpLeg" }) warp.Pin(Old(side + bone), New(side + bone));
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Pinky" })
                {
                    for (int k = 1; k <= 3; k++) warp.Pin(Old($"{side}Hand{finger}{k}"), New($"{side}Hand{finger}{k}"));
                    Vector3 last = Old($"{side}Hand{finger}3"), tip = last - Old($"{side}Hand{finger}2");
                    warp.Pin(last + tip, New($"{side}Hand{finger}3") + tip);
                }
                // Limbs keep their thickness between the joints.
                Limb(warp, Old(side + "Arm"), Old(side + "ForeArm"), New(side + "Arm"), New(side + "ForeArm"), 0.045f, Vector3.up, Vector3.forward, 0.45f, 0.75f);
                Limb(warp, Old(side + "ForeArm"), Old(side + "Hand"), New(side + "ForeArm"), New(side + "Hand"), 0.036f, Vector3.up, Vector3.forward, 0.25f, 0.8f);
            }
            // The toe joints of the two rigs are different points of the foot, so feet and shoes follow the ankle, on the ground.
            warp.legTop = 0.93f; warp.legFull = 0.80f;
            warp.hipHeight = Old("LeftUpLeg").y; warp.kneeHeight = Old("LeftLeg").y; warp.ankleHeight = Old("LeftFoot").y;
            warp.hipShift = New("LeftUpLeg") - Old("LeftUpLeg");
            warp.kneeShift = New("LeftLeg") - Old("LeftLeg");
            warp.ankleShift = New("LeftFoot") - Old("LeftFoot");
            warp.ankleShift.y = 0f;

            // Around the neck only as far up as the shoulders and neck joint go, so collars and straps keep their shape.
            // The new neck is longer; CloseNeck stretches it the rest of the way.
            Vector3 middle = Centre(body, bodyNeck), newMiddle = middle + (New("Neck") - Old("Neck")) * CollarRise;
            for (int i = 0; i < bodyNeck.Count; i += 4)
            {
                Vector3 around = body.vertices[bodyNeck[i]] - middle;
                warp.Pin(middle + around, newMiddle + new Vector3(around.x * CollarWidth, around.y, around.z * CollarWidth));
            }
            warp.Solve();
            return warp;
        }

        private static void Limb(Warp warp, Vector3 a, Vector3 b, Vector3 newA, Vector3 newB, float radius, Vector3 u, Vector3 w, params float[] at)
        {
            foreach (float t in at)
                foreach (Vector3 side in new[] { u, -u, w, -w })
                    warp.Pin(Vector3.Lerp(a, b, t) + side * radius, Vector3.Lerp(newA, newB, t) + side * radius * LimbGirth);
        }

        // ------------------------------------------------------------------ neck

        // The open edge at the neck: the highest edge loop for a body, the lowest for a head.
        private static List<int> NeckEdge(Baked part)
        {
            var ids = new Dictionary<Vector3Int, int>();
            var same = new int[part.vertices.Length];
            for (int i = 0; i < same.Length; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(part.vertices[i] * 4000f);
                if (!ids.TryGetValue(key, out same[i])) ids[key] = same[i] = i;
            }
            var edges = new Dictionary<(int, int), int>();
            for (int i = 0; i < part.triangles.Length; i += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = same[part.triangles[i + e]], b = same[part.triangles[i + (e + 1) % 3]];
                    if (a == b) continue;
                    var key = a < b ? (a, b) : (b, a);
                    edges.TryGetValue(key, out int count);
                    edges[key] = count + 1;
                }
            var next = new Dictionary<int, List<int>>();
            void Link(int a, int b) { if (!next.TryGetValue(a, out List<int> l)) next[a] = l = new List<int>(); l.Add(b); }
            foreach (KeyValuePair<(int, int), int> e in edges) if (e.Value == 1) { Link(e.Key.Item1, e.Key.Item2); Link(e.Key.Item2, e.Key.Item1); }

            var seen = new HashSet<int>();
            List<int> best = new List<int>();
            float bestScore = float.MinValue;
            foreach (int start in next.Keys)
            {
                if (seen.Contains(start)) continue;
                var loop = new List<int>();
                var open = new Stack<int>();
                open.Push(start);
                while (open.Count > 0)
                {
                    int c = open.Pop();
                    if (!seen.Add(c)) continue;
                    loop.Add(c);
                    foreach (int d in next[c]) open.Push(d);
                }
                float width = loop.Max(i => part.vertices[i].x) - loop.Min(i => part.vertices[i].x);
                float height = loop.Average(i => part.vertices[i].y), rise = loop.Max(i => part.vertices[i].y) - loop.Min(i => part.vertices[i].y);
                float middle = Mathf.Abs(loop.Average(i => part.vertices[i].x));
                // Around the middle, neck-sized and roughly level; the neck is where the body is highest and the only such edge of a head.
                if (loop.Count < 8 || width < 0.06f || width > 0.14f || middle > 0.02f || rise > 0.05f) continue;
                if (height > bestScore) { bestScore = height; best = loop; }
            }
            return best;
        }

        private static Vector3 Centre(Baked part, List<int> loop)
        {
            Vector3 min = part.vertices[loop[0]], max = min;
            foreach (int i in loop) { min = Vector3.Min(min, part.vertices[i]); max = Vector3.Max(max, part.vertices[i]); }
            return (min + max) / 2f;
        }

        private static float Angle(Vector3 p, Vector3 centre) => Mathf.Atan2(p.x - centre.x, p.z - centre.z) * Mathf.Rad2Deg;

        // The point of the head's neck edge in the same direction from the middle of the neck.
        private static NeckPoint OnEdge(Baked head, List<int> edge, Vector3 centre, Vector3 at, Vector3 from)
        {
            float angle = Angle(at, centre), under = float.MaxValue, over = float.MaxValue;
            int a = edge[0], b = edge[0];
            foreach (int i in edge)
            {
                float d = Mathf.Repeat(Angle(head.vertices[i], centre) - angle, 360f);
                if (d < over) { over = d; b = i; }
                if (360f - d < under) { under = 360f - d; a = i; }
            }
            float t = under + over > 0.001f ? under / (under + over) : 0f;
            var weights = new Dictionary<string, float>();
            foreach (KeyValuePair<string, float> w in head.weights[a]) weights[w.Key] = w.Value * (1f - t);
            foreach (KeyValuePair<string, float> w in head.weights[b]) { weights.TryGetValue(w.Key, out float have); weights[w.Key] = have + w.Value * t; }
            return new NeckPoint
            {
                from = from,
                move = Vector3.Lerp(head.vertices[a], head.vertices[b], t) - at,
                normal = Vector3.Slerp(head.normals[a], head.normals[b], t).normalized,
                weights = weights,
            };
        }

        private static void CloseNeck(Baked part, Vector3[] before, List<NeckPoint> edge, bool skin)
        {
            Vector3 middle = Vector3.zero;
            foreach (NeckPoint p in edge) middle += p.from / edge.Count;
            float Out(Vector3 v) => new Vector2(v.x - middle.x, v.z - middle.z).magnitude;
            for (int i = 0; i < before.Length; i++)
            {
                float nearest = float.MaxValue, edgeOut = 0f;
                foreach (NeckPoint p in edge)
                {
                    float d = (p.from - before[i]).magnitude;
                    if (d < nearest) { nearest = d; edgeOut = Out(p.from); }
                }
                // Only the neck itself is stretched: a jacket's collar stands a little way outside it and stays where it is.
                float outside = Mathf.InverseLerp(0f, NeckRoom, Out(before[i]) - edgeOut);
                if (nearest >= NeckBlend || outside >= 1f) continue;
                // Average of the edge points around, the closest counting most; exactly the edge point on the edge itself.
                float total = 0f;
                Vector3 move = Vector3.zero, normal = Vector3.zero;
                var weights = new Dictionary<string, float>();
                foreach (NeckPoint p in edge)
                {
                    float w = 1f / ((p.from - before[i]).sqrMagnitude + 1e-8f);
                    total += w;
                    move += p.move * w;
                    normal += p.normal * w;
                    foreach (KeyValuePair<string, float> b in p.weights) { weights.TryGetValue(b.Key, out float have); weights[b.Key] = have + b.Value * w; }
                }
                float k = Mathf.SmoothStep(1f, 0f, nearest / NeckBlend) * Mathf.SmoothStep(1f, 0f, outside);
                part.vertices[i] += move / total * k;
                if (skin) part.normals[i] = Vector3.Slerp(part.normals[i], normal.normalized, k * k).normalized;
                var mixed = new Dictionary<string, float>();
                foreach (KeyValuePair<string, float> b in part.weights[i]) mixed[b.Key] = b.Value * (1f - k);
                foreach (KeyValuePair<string, float> b in weights) { mixed.TryGetValue(b.Key, out float have); mixed[b.Key] = have + b.Value / total * k; }
                part.weights[i] = mixed;
            }
        }

        // ------------------------------------------------------------------ hair and skin colour

        // Skull onto skull: width from the heads, height from eyes to crown, depth from the back of the head to the eyes.
        private static void FitHair(Baked hair, Baked oldHead, Baked oldEyes, Baked head, Baked eyes)
        {
            Bounds a = Box(oldHead), b = Box(head), ea = Box(oldEyes), eb = Box(eyes);
            float x = b.size.x / a.size.x * HairRoom;
            float y = (b.max.y - eb.center.y) / (a.max.y - ea.center.y) * HairRoom;
            float z = (eb.max.z - b.min.z) / (ea.max.z - a.min.z) * HairRoom;
            float midOld = (ea.max.z + a.min.z) / 2f, midNew = (eb.max.z + b.min.z) / 2f;
            for (int i = 0; i < hair.vertices.Length; i++)
            {
                Vector3 p = hair.vertices[i];
                hair.vertices[i] = new Vector3((p.x - a.center.x) * x + b.center.x, (p.y - ea.center.y) * y + eb.center.y, (p.z - midOld) * z + midNew);
                Vector3 n = hair.normals[i];
                hair.normals[i] = new Vector3(n.x / x, n.y / y, n.z / z).normalized;
            }
        }

        private static Bounds Box(Baked part)
        {
            var box = new Bounds(part.vertices[0], Vector3.zero);
            foreach (Vector3 v in part.vertices) box.Encapsulate(v);
            return box;
        }

        private static Material SkinMaterial(Material old)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(SkinMaterialPath);
            if (material == null)
            {
                material = new Material(old);
                AssetDatabase.CreateAsset(material, SkinMaterialPath);
            }
            else material.CopyPropertiesFromMaterial(old);
            material.SetColor("_BaseColor", SkinTint);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
