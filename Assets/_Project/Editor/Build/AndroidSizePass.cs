using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Tools > OpenworldCrime > Build > Android Size Pass.
    /// Shrinks the Android build where most of it is: textures. Every texture the build uses (the enabled build scenes and
    /// everything under Resources) gets an Android override - ASTC 6x6 (a third of the old 1 byte per pixel), at most 2048
    /// pixels (4096 for the big shared atlases, so the city keeps its detail; 1024 for normal maps). Lightmaps, read/write
    /// textures and texture arrays are left as they are. Meshes: unused vertex data (channels no shader in the build reads) is
    /// stripped. The PC / editor look is not touched (Android overrides only).
    /// Textures whose size is not a power of two (1254x1254, 4096x3072 ...) with no resize were stored UNCOMPRESSED in the
    /// Android build (4 bytes per pixel - the hospital facade atlas alone was 64 MB): they are scaled to the nearest power of
    /// two (UVs unaffected), so they compress too. Sprites / UI keep their exact size.
    /// Analyze writes Temp/AndroidSizePass.txt (current vs new size per texture) without changing anything.
    /// </summary>
    public static class AndroidSizePass
    {
        const string Report = "Temp/AndroidSizePass.txt";
        const TextureImporterFormat Format = TextureImporterFormat.ASTC_6x6;

        [MenuItem("Tools/OpenworldCrime/Build/Android Size Pass - Analyze")]
        public static void Analyze() => Run(false);

        [MenuItem("Tools/OpenworldCrime/Build/Android Size Pass - Apply")]
        public static void Apply() => Run(true);

        /// <summary>Runs on the next editor tick (so a remote caller returns at once); writes the report when done.</summary>
        public static void RunLater(bool apply)
        {
            if (File.Exists(Report)) File.Delete(Report);
            EditorApplication.delayCall += () => Run(apply);
        }

        static void Run(bool apply)
        {
            var log = new StringBuilder();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var sceneDeps = new HashSet<string>(AssetDatabase.GetDependencies(scenes, true));
            var resources = AssetDatabase.FindAssets("", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.Contains("/Resources/") && !p.Contains("/Editor/") && !AssetDatabase.IsValidFolder(p)).ToArray();
            var resDeps = new HashSet<string>(AssetDatabase.GetDependencies(resources, true));
            var all = new HashSet<string>(sceneDeps);
            all.UnionWith(resDeps);

            long before = 0, after = 0;
            int changed = 0, skipped = 0;
            var rows = new List<(long now, long next, string line)>();
            try
            {
                if (apply) AssetDatabase.StartAssetEditing();
                foreach (string path in all)
                {
                    var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (ti == null) continue;
                    var tex = AssetDatabase.LoadAssetAtPath<Texture>(path);
                    if (tex == null) continue;
                    int w = tex.width, h = tex.height;
                    var android = ti.GetPlatformTextureSettings("Android");
                    long now = Estimate(w, h, android.overridden ? android.maxTextureSize : ti.maxTextureSize,
                                        android.overridden ? android.format : TextureImporterFormat.Automatic, ti.mipmapEnabled);
                    before += now;

                    string why = Skip(ti, path);
                    if (why != null)
                    {
                        after += now;
                        skipped++;
                        rows.Add((now, now, path + "  (kept: " + why + ")"));
                        continue;
                    }
                    int cap = Cap(ti, path, Mathf.Max(w, h));
                    int maxSize = Mathf.Min(cap, android.overridden ? android.maxTextureSize : ti.maxTextureSize);
                    maxSize = Mathf.Max(32, maxSize);
                    ti.GetSourceTextureWidthAndHeight(out int sw, out int sh);
                    bool npot = !Mathf.IsPowerOfTwo(sw) || !Mathf.IsPowerOfTwo(sh);
                    bool scaleToPot = npot && ti.npotScale == TextureImporterNPOTScale.None &&
                                      ti.textureType != TextureImporterType.Sprite && ti.textureType != TextureImporterType.GUI;
                    long next = Estimate(w, h, maxSize, Format, ti.mipmapEnabled);
                    after += next;
                    rows.Add((now, next, path + "  " + w + "x" + h + " -> " + Mathf.Min(maxSize, Mathf.Max(w, h)) + " ASTC 6x6"));
                    if (!apply) continue;
                    if (android.overridden && android.format == Format && android.maxTextureSize == maxSize && !scaleToPot) continue;
                    if (scaleToPot) ti.npotScale = TextureImporterNPOTScale.ToNearest;
                    android.overridden = true;
                    android.format = Format;
                    android.maxTextureSize = maxSize;
                    android.compressionQuality = 50;
                    ti.SetPlatformTextureSettings(android);
                    ti.SaveAndReimport();
                    changed++;
                }
            }
            finally
            {
                if (apply) AssetDatabase.StopAssetEditing();
            }

            if (apply)
            {
                PlayerSettings.stripUnusedMeshComponents = true;
                AssetDatabase.SaveAssets();
            }

            log.AppendLine((apply ? "APPLIED" : "ANALYSIS") + ": textures in the build " + rows.Count + ", skipped " + skipped + (apply ? ", reimported " + changed : ""));
            log.AppendLine("Estimated texture data: " + Mb(before) + " -> " + Mb(after));
            log.AppendLine("Strip unused mesh data: " + PlayerSettings.stripUnusedMeshComponents);
            log.AppendLine();
            log.AppendLine("Biggest savings:");
            foreach (var r in rows.OrderByDescending(r => r.now - r.next).Take(40))
                log.AppendLine("  " + Mb(r.now) + " -> " + Mb(r.next) + "  " + r.line);
            log.AppendLine();
            log.AppendLine("Heaviest assets pulled in only by Resources (in every build whether used or not):");
            var heavy = new List<(long size, string path)>();
            foreach (string p in resDeps)
            {
                if (sceneDeps.Contains(p)) continue;
                var fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 2 * 1048576) heavy.Add((fi.Length, p));
            }
            foreach (var x in heavy.OrderByDescending(x => x.size).Take(30)) log.AppendLine("  " + Mb(x.size) + " (file)  " + x.path);
            var roots = new List<(long size, string path)>();
            foreach (string r in resources)
            {
                long s = 0;
                foreach (string d in AssetDatabase.GetDependencies(r, true))
                {
                    if (sceneDeps.Contains(d)) continue;
                    var fi = new FileInfo(d);
                    if (fi.Exists) s += fi.Length;
                }
                if (s > 5 * 1048576) roots.Add((s, r));
            }
            log.AppendLine();
            log.AppendLine("Resources roots by the files only they bring in:");
            foreach (var x in roots.OrderByDescending(x => x.size).Take(25)) log.AppendLine("  " + Mb(x.size) + "  " + x.path);
            File.WriteAllText(Report, log.ToString());
            Debug.Log("[AndroidSizePass] " + log.ToString().Split('\n')[0] + " - report in " + Report);
        }

        // Textures this pass does not touch.
        static string Skip(TextureImporter ti, string path)
        {
            if (ti.textureType == TextureImporterType.Lightmap || ti.textureType == TextureImporterType.DirectionalLightmap ||
                ti.textureType == TextureImporterType.Shadowmask) return "lightmap";
            if (path.EndsWith(".exr") || path.EndsWith(".hdr")) return "HDR";
            if (ti.isReadable) return "read/write (scripts read its pixels)";
            if (ti.textureShape == TextureImporterShape.Texture2DArray || ti.textureShape == TextureImporterShape.Texture3D) return "array/3D";
            if (ti.textureType == TextureImporterType.SingleChannel || ti.textureType == TextureImporterType.Cookie) return "single channel/cookie";
            return null;
        }

        // Things that never fill a phone screen: people, weapons, the Invector UI kit, the airport's props. Half the city's size.
        static readonly string[] SmallOnScreen =
        {
            "Assets/PopulationSystem/", "Assets/Invector-3rdPersonController/", "Assets/Player/Models/", "Assets/female character/",
            "Assets/Prototype Collection/", "Assets/HQ Hangar Free/", "Assets/Resources/Characters/", "Assets/_Project/Characters/",
        };

        static int Cap(TextureImporter ti, string path, int size)
        {
            foreach (string folder in SmallOnScreen)
                if (path.StartsWith(folder)) return ti.textureType == TextureImporterType.NormalMap ? 512 : 1024;
            if (ti.textureType == TextureImporterType.NormalMap) return 1024;
            if (ti.textureType == TextureImporterType.Sprite || ti.textureType == TextureImporterType.GUI) return 2048;
            bool atlas = Path.GetFileName(path).IndexOf("atlas", System.StringComparison.OrdinalIgnoreCase) >= 0;
            return atlas && size >= 4096 ? 4096 : 2048;
        }

        // Bytes on disk/in memory for a texture at the given max size and Android format (mip chain adds a third).
        static long Estimate(int w, int h, int maxSize, TextureImporterFormat format, bool mips)
        {
            float scale = Mathf.Min(1f, maxSize / (float)Mathf.Max(1, Mathf.Max(w, h)));
            double px = (double)Mathf.Max(1, Mathf.RoundToInt(w * scale)) * Mathf.Max(1, Mathf.RoundToInt(h * scale));
            float bpp;
            switch (format)
            {
                case TextureImporterFormat.ASTC_4x4: bpp = 1f; break;
                case TextureImporterFormat.ASTC_5x5: bpp = 0.64f; break;
                case TextureImporterFormat.ASTC_6x6: bpp = 0.445f; break;
                case TextureImporterFormat.ASTC_8x8: bpp = 0.25f; break;
                case TextureImporterFormat.ASTC_10x10: bpp = 0.16f; break;
                case TextureImporterFormat.ASTC_12x12: bpp = 0.111f; break;
                case TextureImporterFormat.ETC2_RGB4: case TextureImporterFormat.ETC_RGB4: bpp = 0.5f; break;
                case TextureImporterFormat.RGBA32: bpp = 4f; break;
                case TextureImporterFormat.RGB24: bpp = 3f; break;
                case TextureImporterFormat.RGBA16: case TextureImporterFormat.RGB16: bpp = 2f; break;
                default: bpp = 1f; break;   // Automatic on Android: about 1 byte per pixel (ETC2 / ASTC 4x4)
            }
            return (long)(px * bpp * (mips ? 1.333 : 1.0));
        }

        // Meshes: Low mesh compression on every model / mesh asset the build uses. Positions keep a sub-millimetre precision
        // (no cracks between road or building pieces); the build file shrinks and the meshes are decompressed when loaded.
        [MenuItem("Tools/OpenworldCrime/Build/Android Size Pass - Meshes")]
        public static void Meshes() => RunMeshes();

        public static void MeshesLater()
        {
            if (File.Exists(MeshReport)) File.Delete(MeshReport);
            EditorApplication.delayCall += RunMeshes;
        }

        const string MeshReport = "Temp/AndroidSizePassMeshes.txt";

        static void RunMeshes()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var resources = AssetDatabase.FindAssets("", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.Contains("/Resources/") && !p.Contains("/Editor/") && !AssetDatabase.IsValidFolder(p)).ToArray();
            var all = new HashSet<string>(AssetDatabase.GetDependencies(scenes, true));
            all.UnionWith(AssetDatabase.GetDependencies(resources, true));
            int models = 0, meshAssets = 0;
            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (string path in all)
                {
                    if (AssetImporter.GetAtPath(path) is ModelImporter mi)
                    {
                        if (mi.meshCompression != ModelImporterMeshCompression.Off) continue;
                        mi.meshCompression = ModelImporterMeshCompression.Low;
                        mi.SaveAndReimport();
                        models++;
                    }
                    else if (path.EndsWith(".asset"))
                    {
                        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                        {
                            if (!(o is Mesh mesh) || MeshUtility.GetMeshCompression(mesh) != ModelImporterMeshCompression.Off) continue;
                            MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Low);
                            EditorUtility.SetDirty(mesh);
                            meshAssets++;
                        }
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.SaveAssets();
            }
            string result = "Mesh compression Low: " + models + " models, " + meshAssets + " mesh assets";
            File.WriteAllText(MeshReport, result);
            Debug.Log("[AndroidSizePass] " + result);
        }

        // The rest: the app icon's source (icons go into the build uncompressed; Android uses at most 432 px), the radio songs
        // (lighter Vorbis), and Android starting on the phone pipeline (quality level Simple / Mobile_RPAsset) instead of the
        // PC one, so the splash and menu do not run Forward+, soft shadows and SSAO on a phone.
        [MenuItem("Tools/OpenworldCrime/Build/Android Size Pass - Icon, Audio, Startup Quality")]
        public static string Extras()
        {
            var log = new StringBuilder();
            foreach (var icon in PlayerSettings.GetIconsForTargetGroup(BuildTargetGroup.Unknown))
            {
                if (icon == null) continue;
                var ti = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(icon)) as TextureImporter;
                if (ti == null || ti.maxTextureSize <= 1024) continue;
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
                log.AppendLine("Icon " + icon.name + ": max 1024");
            }
            int songs = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/GTARadio" }))
            {
                var ai = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as AudioImporter;
                if (ai == null) continue;
                var android = ai.ContainsSampleSettingsOverride("Android") ? ai.GetOverrideSampleSettings("Android") : ai.defaultSampleSettings;
                if (android.compressionFormat == AudioCompressionFormat.Vorbis && android.quality <= 0.35f) continue;
                android.compressionFormat = AudioCompressionFormat.Vorbis;
                android.quality = 0.35f;
                ai.SetOverrideSampleSettings("Android", android);
                ai.SaveAndReimport();
                songs++;
            }
            log.AppendLine("Radio clips at Vorbis 35 %: " + songs);

            // Android's default quality level -> the one that uses the phone pipeline.
            var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var perPlatform = quality.FindProperty("m_PerPlatformDefaultQuality");
            int mobileLevel = -1;
            for (int i = 0; i < QualitySettings.names.Length; i++)
                if (QualitySettings.GetRenderPipelineAssetAt(i) != null && QualitySettings.GetRenderPipelineAssetAt(i).name == "Mobile_RPAsset") mobileLevel = i;
            for (int i = 0; perPlatform != null && i < perPlatform.arraySize && mobileLevel >= 0; i++)
            {
                var entry = perPlatform.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("first").stringValue != "Android") continue;
                var level = entry.FindPropertyRelative("second");
                log.AppendLine("Android default quality level " + level.intValue + " -> " + mobileLevel);
                level.intValue = mobileLevel;
            }
            quality.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        static string Mb(long bytes) => (bytes / 1048576f).ToString("F1") + " MB";
    }
}
