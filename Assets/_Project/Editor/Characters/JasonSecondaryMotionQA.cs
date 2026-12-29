using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using Object = UnityEngine.Object;

namespace OpenworldCrime.EditorTools
{
    // Runs only on an isolated studio copy. Never changes a scene instance or a material asset.
    internal static class JasonSecondaryMotionQA
    {
        const int Pixels = 224;
        static readonly string[] Examples = { "T_Shirt1", "HShirt", "Shirt_41", "Shirt_31", "polySurface93" };

        sealed class Shape
        {
            public readonly SkinnedMeshRenderer Part;
            readonly int follow, flutter;
            float x, y;
            public float Peak;

            public Shape(SkinnedMeshRenderer part)
            {
                Part = part;
                follow = part.sharedMesh.GetBlendShapeIndex("Jason_Follow");
                flutter = part.sharedMesh.GetBlendShapeIndex("Jason_Flutter");
                if (follow < 0 || flutter < 0) throw new Exception(part.name + " missing secondary shapes");
            }

            public float Read(bool remember = false)
            {
                float a = Part.GetBlendShapeWeight(follow), b = Part.GetBlendShapeWeight(flutter);
                if (!float.IsFinite(a + b)) throw new Exception("Nonfinite weights on " + Part.name);
                if (remember) { x = a; y = b; }
                float weight = Mathf.Max(Mathf.Abs(a), Mathf.Abs(b));
                Peak = Mathf.Max(Peak, weight);
                return weight;
            }

            public void Show(bool on)
            {
                Part.SetBlendShapeWeight(follow, on ? x : 0);
                Part.SetBlendShapeWeight(flutter, on ? y : 0);
            }

            public float MaxDistance()
            {
                Show(false);
                var initial = JasonDeepPoseAudit.Bake(Part);
                Show(true);
                var moved = JasonDeepPoseAudit.Bake(Part);
                float max = 0;
                for (int i = 0; i < initial.Length; ++i)
                {
                    float d = (moved[i] - initial[i]).sqrMagnitude;
                    if (!float.IsFinite(d)) throw new Exception("Nonfinite vertex on " + Part.name);
                    max = Mathf.Max(max, d);
                }
                return Mathf.Sqrt(max) * 1000f;
            }
        }

        static void SwapAll(IEnumerable<SkinnedMeshRenderer> clothes, StringBuilder log)
        {
            int count=0;
            foreach (var part in clothes)
            {
                var before=JasonDeepPoseAudit.Bake(part);
                var slots=part.sharedMaterials;
                if(slots.Length==0 || slots.Any(m=>!m || !m.HasProperty("_BaseMap")))
                    throw new Exception("Check garment material "+part.name);
                var trial=slots.Select(m=>new Material(m)).ToArray();
                try
                {
                    foreach (var mat in trial)
                    {
                        mat.SetTexture("_BaseMap",Texture2D.grayTexture);
                        if (mat.HasProperty("_BumpMap"))mat.SetTexture("_BumpMap",null);
                    }
                    part.sharedMaterials=trial;
                    var after=JasonDeepPoseAudit.Bake(part);
                    if(after.Length!=before.Length || !after.SequenceEqual(before))
                        throw new Exception("Material swap altered motion: "+part.name);
                    count++;
                }
                finally
                {
                    part.sharedMaterials=slots;
                    foreach(var m in trial) Object.DestroyImmediate(m);
                }
            }
            log.AppendLine("Verified independent material and texture replacement on "+count+" garments at the sampled walk pose.");
        }

        static void SwapTest(SkinnedMeshRenderer shirt, StringBuilder log)
        {
            var original = shirt.sharedMaterial;
            var atlas = AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/_Project/Characters/Jason/FinalFit/tops_open_gravecity.mat");
            if (!atlas || !atlas.mainTexture) throw new Exception("Missing HShirt material or map");
            var clone = new Material(atlas);
            var before = JasonDeepPoseAudit.Bake(shirt);
            try
            {
                void Check()
                {
                    var after = JasonDeepPoseAudit.Bake(shirt);
                    if (before.Length != after.Length) throw new Exception("Vertex count changed on swap");
                    for (int i = 0; i < before.Length; ++i)
                        if ((before[i] - after[i]).sqrMagnitude > 1e-10f)
                            throw new Exception("Geometry changed on texture swap");
                }
                shirt.sharedMaterial = clone;
                clone.mainTexture = Texture2D.whiteTexture;
                Check();
                clone.mainTexture = atlas.mainTexture;
                Check();
                shirt.sharedMaterial = atlas;
                Check();
                log.AppendLine("HShirt: same animated geometry within 0.01 mm on cloned Lit material, white texture, restored atlas and original material.");
            }
            finally { shirt.sharedMaterial = original; Object.DestroyImmediate(clone); }
        }

        // Recolour just the preview instance to identify garment, base skin and pants
        // independent of texture art. Keep culling consistent with the source garment.
        sealed class Tags : IDisposable
        {
            readonly Dictionary<SkinnedMeshRenderer, Material[]> saved = new();
            readonly Dictionary<int, Material> tags = new();

            public void Set(SkinnedMeshRenderer r, int id)
            {
                var originals = r.sharedMaterials;
                saved.Add(r, originals);
                var slots = new Material[originals.Length];
                for (int i = 0; i < slots.Length; ++i)
                {
                    var source = originals[i];
                    int cull = source && source.HasProperty("_Cull") ? (int)source.GetFloat("_Cull") : 2;
                    int key = 10 * id + cull;
                    if (!tags.TryGetValue(key, out var m))
                    {
                        var shader = Shader.Find("Universal Render Pipeline/Unlit");
                        if (!shader || !shader.isSupported) throw new Exception("URP Unlit unavailable for mask QA");
                        m = new Material(shader);
                        m.SetColor("_BaseColor", id == 1 ? Color.blue : id == 2 ? Color.red : id == 3 ? Color.green : Color.white);
                        m.SetFloat("_Cull", cull);
                        tags.Add(key, m);
                    }
                    slots[i] = m;
                }
                r.sharedMaterials = slots;
            }

            public void Dispose()
            {
                foreach (var pair in saved) pair.Key.sharedMaterials = pair.Value;
                foreach (var m in tags.Values) Object.DestroyImmediate(m);
            }
        }

        // A whole audit can run during one Editor update. Camera.Render may
        // otherwise reuse the GPU-skinned buffers from the first pose it saw.
        // Freeze this one pose on the CPU once, then reuse both buffers across
        // all outfits, mask passes and view angles.
        sealed class Snapshots : IDisposable
        {
            sealed class Snapshot
            {
                public SkinnedMeshRenderer source;
                public bool initial;
                public GameObject child;
                public MeshFilter filter;
                public MeshRenderer renderer;
                public Mesh off, on;
            }
            readonly List<Snapshot> entries = new();

            public void Prepare(IEnumerable<SkinnedMeshRenderer> parts, Action<bool> weights)
            {
                weights(false);
                try
                {
                    foreach (var r in parts)
                    {
                        if (!r.enabled || !r.gameObject.activeInHierarchy)
                            throw new Exception("Hidden source when baking " + r.name);
                        var s = new Snapshot { source = r, initial = r.enabled };
                        entries.Add(s);
                        s.off = new Mesh();
                        r.BakeMesh(s.off, false);
                        s.off.RecalculateBounds();
                    }
                }
                finally { weights(true); }

                foreach (var s in entries)
                {
                    var r = s.source;
                    if (r.sharedMesh.GetBlendShapeIndex(JasonSecondaryMotion.First) >= 0)
                    {
                        s.on = new Mesh();
                        r.BakeMesh(s.on, false);
                        s.on.RecalculateBounds();
                    }
                    s.child = new GameObject("QA snapshot " + r.name);
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(s.child, r.gameObject.scene);
                    s.child.transform.SetParent(r.transform, false);
                    s.child.layer = r.gameObject.layer;
                    s.filter = s.child.AddComponent<MeshFilter>();
                    s.renderer = s.child.AddComponent<MeshRenderer>();
                    s.renderer.renderingLayerMask = r.renderingLayerMask;
                    r.enabled = false;
                }
                SyncMaterials();
            }

            public void SyncMaterials()
            {
                foreach (var s in entries) s.renderer.sharedMaterials = s.source.sharedMaterials;
            }

            public void Show(bool moved)
            {
                foreach (var s in entries)
                    if (s.source.gameObject.activeInHierarchy)
                        s.filter.sharedMesh = moved && s.on ? s.on : s.off;
            }

            public void Dispose()
            {
                foreach (var s in entries)
                {
                    if (s.source) s.source.enabled = s.initial;
                    if (s.child) Object.DestroyImmediate(s.child);
                    if (s.off) Object.DestroyImmediate(s.off);
                    if (s.on) Object.DestroyImmediate(s.on);
                }
            }
        }

        static Color32[] Capture(CharacterStudio studio, Bounds bounds, float yaw, string path)
        {
            var image = studio.Photograph(bounds, yaw, 672);
            try { File.WriteAllBytes(path, image.EncodeToPNG()); return image.GetPixels32(); }
            finally { Object.DestroyImmediate(image); }
        }

        static byte[] Mask(CharacterStudio studio, Bounds bounds, float yaw)
        {
            var image = studio.Photograph(bounds, yaw, Pixels);
            try
            {
                var map = new byte[Pixels * Pixels];
                var p = image.GetPixels32();
                for (int i = 0; i < p.Length; ++i)
                {
                    var c = p[i];
                    if (c.b > 160 && c.r < 90 && c.g < 90) map[i] = 1;
                    else if (c.r > 160 && c.g < 90 && c.b < 90) map[i] = 2;
                    else if (c.g > 160 && c.r < 90 && c.b < 90) map[i] = 3;
                    else if (c.r + c.g + c.b > 24) map[i] = 4;
                }
                return map;
            }
            finally { Object.DestroyImmediate(image); }
        }

        // Visibility regression screen, not a collision solver. Exclude the outer
        // one-pixel garment contour so normal sleeve / hem movement isn't a hole.
        static void Compare(byte[] off, byte[] on, string label, StringBuilder log)
        {
            int cloth = 0, gaps = 0, skin = 0, pants = 0, centre = 0, oldCentre = 0;
            for (int y = 1; y < Pixels - 1; y++)
            for (int x = 1; x < Pixels - 1; x++)
            {
                int i = y * Pixels + x;
                if (Math.Abs(x - Pixels / 2) < 9 && Math.Abs(y - Pixels / 2) < 42)
                {
                    if (on[i] == 0) centre++;
                    if (off[i] == 0) oldCentre++;
                }
                if (off[i] != 1 || off[i - 1] != 1 || off[i + 1] != 1 ||
                    off[i - Pixels] != 1 || off[i + Pixels] != 1) continue;
                cloth++;
                if (on[i] == 0) gaps++;
                if (on[i] == 2) skin++;
                if (on[i] == 3) pants++;
            }
            if (cloth < 500) throw new Exception("No garment in test view " + label);
            log.AppendLine($"{label}, {cloth}, {gaps}, {skin}, {pants}, {oldCentre}, {centre}");
        }

        static void Controls(JasonSecondaryMotion motion, Shape[] shapes,
            Dictionary<string, SkinnedMeshRenderer> parts, StringBuilder log)
        {
            var shirt = shapes.Single(s => s.Part.name == "HShirt");
            var tee = shapes.Single(s => s.Part.name == "T_Shirt1");
            var hair = shapes.Single(s => s.Part.name == "MaleHair");
            var cap = parts["Cap"].gameObject;
            void Tick(float distance = 1)
            {
                for (int i = 0; i < 4; i++) motion.Step(1f/30f, false, distance);
            }
            void Check(string test, bool ok)
            {
                if (!ok) throw new Exception("Motion control failed: " + test);
            }
            bool Active(Shape s) => s.Read() > .001f;
            motion.ResetMotion();
            motion.clothMotion = motion.hairMotion = motion.distanceFade = true;
            cap.SetActive(false);
            shirt.Part.gameObject.SetActive(true);
            tee.Part.gameObject.SetActive(false);
            Tick();
            Check("near", Active(shirt) && Active(hair) && !Active(tee));
            cap.SetActive(true);
            Tick();
            Check("cap", !Active(hair) && Active(shirt));
            cap.SetActive(false);
            shirt.Part.gameObject.SetActive(false);
            tee.Part.gameObject.SetActive(true);
            Tick();
            Check("shirt swap and cap removal", !Active(shirt) && Active(tee) && Active(hair));
            motion.clothMotion = false;
            Tick();
            Check("cloth disabled", !Active(tee) && Active(hair));
            motion.clothMotion = true;
            motion.hairMotion = false;
            Tick();
            Check("hair disabled", Active(tee) && !Active(hair));
            motion.hairMotion = true;
            Tick();
            Tick(Mathf.Max(motion.fullDistance, motion.stopDistance) + 3);
            Check("beyond limit", shapes.All(s => !Active(s)));
            Tick();
            Check("return from distance", Active(tee) && Active(hair));
            motion.ResetMotion();
            Check("rest pose", shapes.All(s => !Active(s)));
            log.AppendLine("Controls OK: near, cap on/off, HShirt to T_Shirt1, individual cloth/hair switches, distance stop and resume, rest pose.");
        }

        public static void Run(StringBuilder log, string dir)
        {
            Directory.CreateDirectory(dir);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(JasonDeepPoseAudit.Prefab);
            using var studio = new CharacterStudio(prefab);
            var model = studio.Model;
            var motion = model.GetComponent<JasonSecondaryMotion>();
            var preview = model.GetComponent<JasonAnimationPreview>();
            var animator = model.GetComponent<Animator>();
            if (!motion || !preview || !animator || !animator.isHuman)
                throw new Exception("Missing motion component, preview or humanoid Animator");
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var parts = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r => r.name);
            var tops = JasonWardrobeDesigns.All().Where(g => g.category == "tops").ToArray();
            var bottoms = JasonWardrobeDesigns.All().Where(g => g.category == "bottoms").ToArray();
            var trousers = bottoms.SelectMany(g => g.meshes).ToHashSet();
            var outer = tops.SelectMany(g => g.meshes).ToHashSet();
            var fixedParts = new[] { "Head_1", "Teeth", "Eyes", "EyeBrown", "Eyelash", "Hands", "Hair_0", "MaleHair", "Feet" };
            var groups = tops.ToDictionary(g => g.meshes[0],
                g => fixedParts.Concat(g.skin).Concat(g.meshes).Distinct().ToArray());
            var outfits = (from top in groups from bottom in bottoms
                select (top: top.Key, bottom: bottom.meshes[0],
                    names: top.Value.Concat(bottom.skin).Concat(bottom.meshes).Distinct().ToArray())).ToArray();
            var toBake = outfits.SelectMany(outfit => outfit.names).Distinct().Select(key => parts[key]).ToArray();
            foreach (var r in parts.Values)
            {
                for (var t = r.transform; t && t != model.transform; t = t.parent) t.gameObject.SetActive(true);
                r.updateWhenOffscreen = true;
            }
            model.SetActive(true);
            var shapes = parts.Values.Where(r => outer.Contains(r.name) || r.name == "MaleHair" ||
                (r.sharedMesh && r.sharedMesh.GetBlendShapeIndex("Jason_Follow") >= 0))
                .Select(r => new Shape(r)).ToArray();
            var rows = new StringBuilder("clip, top, bottom, angle, interior, newly_background, newly_skin, newly_bottom, centre_background_off, centre_background_on\n");
            void Weights(bool on) { foreach (var shape in shapes) shape.Show(on); }
            int frames = 0, views = 0;
            for (int k = 0; k < 5; ++k)
            {
                string name = JasonAnimationPreview.State(k);
                var clip = preview.Clip(k);
                if (!clip) throw new Exception("Missing clip " + name);
                var graph = PlayableGraph.Create("Jason secondary motion QA");
                try
                {
                    graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                    var play = AnimationClipPlayable.Create(graph, clip);
                    AnimationPlayableOutput.Create(graph, "Body", animator).SetSourcePlayable(play);
                    graph.Play();
                    foreach (var p in parts.Values) p.gameObject.SetActive(p.name != "Cap");
                    if (k != 4) motion.ResetMotion();
                    const float dt = 1f / 30f;
                    float best = -1, when = 0;
                    int steps = k == 4 ? 1 : Mathf.Clamp(Mathf.CeilToInt(clip.length / dt), 15, 100);
                    for (int f = 0; f < steps; ++f)
                    {
                        float t = f * dt;
                        play.SetTime(t);
                        graph.Evaluate(0);
                        motion.Step(dt, k == 4, 1f);
                        frames++;
                        float score = 0;
                        foreach (var s in shapes) score += s.Read();
                        if (k == 4 && score > .001f) throw new Exception("Motion remained in T-Pose");
                        if (score <= best) continue;
                        best = score;
                        when = t;
                        foreach (var s in shapes) s.Read(true);
                    }
                    play.SetTime(when);
                    graph.Evaluate(0);
                    Weights(true);
                    var mm = shapes.Select(s => s.MaxDistance()).ToArray();
                    log.AppendLine($"{name} {steps} steps, representative pose {when:F3}s, max vertex shift mm: " +
                        string.Join(", ", shapes.Select((s,i) => s.Part.name + "=" + mm[i].ToString("F2"))));
                    if (k == 1)
                    {
                        SwapTest(parts["HShirt"], log);
                        SwapAll(outer.Concat(trousers).Select(key=>parts[key]),log);
                    }
                    var hips = animator.GetBoneTransform(HumanBodyBones.Hips).position;
                    var chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
                    var head = animator.GetBoneTransform(HumanBodyBones.Head).position;
                    var centre = Vector3.Lerp(hips, chest.position, .60f);
                    var area = new Bounds(centre, new Vector3(.84f,.84f,.35f));
                    var photo = new Bounds((hips + head) * .5f + Vector3.up * .04f, new Vector3(1.31f,1.31f,.60f));
                    string example = Examples[k];
                    using var snapshots = new Snapshots();
                    snapshots.Prepare(toBake, Weights);
                    studio.Show(outfits.Single(o => o.top == example && o.bottom == "Pant").names);
                    string prefix = Path.Combine(dir, name + "_" + example);
                    float yaw = k == 3 ? -22 : 12;
                    snapshots.Show(false);
                    var pixelsOff = Capture(studio, photo, yaw, prefix + "_off.png");
                    snapshots.Show(true);
                    var pixelsOn = Capture(studio, photo, yaw, prefix + "_on.png");
                    int changed = 0;
                    for (int p = 0; p < pixelsOff.Length; ++p)
                    {
                        var a = pixelsOff[p]; var b = pixelsOn[p];
                        if (a.r != b.r || a.g != b.g || a.b != b.b || a.a != b.a) changed++;
                    }
                    log.AppendLine($"{name} {example}: {changed} changed pixels on/off at 672px.");
                    if (k != 4 && changed == 0) throw new Exception("No visible motion in " + name + " " + example);

                    using var tags = new Tags();
                    foreach (var r in toBake)
                    {
                        int id = outer.Contains(r.name) ? 1 :
                            r.name.StartsWith("TopBody",StringComparison.Ordinal) || r.name == "BotBody" ? 2 :
                            trousers.Contains(r.name) ? 3 : 4;
                        tags.Set(r, id);
                    }
                    snapshots.SyncMaterials();
                    foreach (var outfit in outfits)
                    {
                        studio.Show(outfit.names);
                        foreach (var part in outfit.names)
                            if (!parts[part].gameObject.activeInHierarchy)
                                throw new Exception("Hidden part " + part);
                        foreach (var angle in new[] { 0f, 180f })
                        {
                            snapshots.Show(false);
                            var before = Mask(studio, area, angle);
                            snapshots.Show(true);
                            var after = k == 4 ? before : Mask(studio, area, angle);
                            Compare(before, after, $"{name}, {outfit.top}, {outfit.bottom}, {angle}", rows);
                            views++;
                        }
                    }
                    File.WriteAllText(Path.Combine(dir,"coverage.csv"), rows.ToString());
                }
                finally { graph.Destroy(); }
            }
            foreach (var shape in shapes)
                if (shape.Peak < .001f) log.AppendLine("Review inactive shape pair on " + shape.Part.name);
            studio.Show(outfits.Single(o => o.top == "HShirt" && o.bottom == "Pant").names);
            Controls(motion, shapes, parts, log);
            log.AppendLine($"{frames} animation steps. {views} front/back views of {tops.Length} tops with {bottoms.Length} bottoms, {Pixels}px. See coverage.csv for screen-space candidates, excluding 1px silhouette edges. T-pose neutral checked by zero weights.");
        }
    }
}
