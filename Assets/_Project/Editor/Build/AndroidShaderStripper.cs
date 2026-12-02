using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenworldCrime.EditorTools
{
    /// <summary>
    /// Android builds only: drops the shader variants of render features that only the PC pipeline (PC_RPAsset) has - soft
    /// shadows, a second shadow cascade, SSAO and Forward+ lighting. URP keeps variants for every pipeline asset the build could
    /// use (the PC one is the project default), and those four features multiply the variants of every lit shader. Phones run
    /// Mobile_RPAsset (no soft shadows, 1 cascade, no SSAO, forward), from the first scene on (Android's default quality level is
    /// Simple / Mobile_RPAsset), so nothing they draw needs them. Other platforms are not touched.
    /// </summary>
    public class AndroidShaderStripper : IPreprocessShaders
    {
        public int callbackOrder => 100;

        static readonly string[] PcOnly =
        {
            "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_SHADOWS_SOFT_MEDIUM", "_SHADOWS_SOFT_HIGH",
            "_MAIN_LIGHT_SHADOWS_CASCADE",
            "_SCREEN_SPACE_OCCLUSION",
            "_FORWARD_PLUS",
        };

        public static int Removed { get; private set; }

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) return;
            for (int i = data.Count - 1; i >= 0; i--)
            {
                var set = data[i].shaderKeywordSet;
                foreach (string name in PcOnly)
                {
                    if (!set.IsEnabled(new ShaderKeyword(name)) && !set.IsEnabled(new ShaderKeyword(shader, name))) continue;
                    data.RemoveAt(i);
                    Removed++;
                    break;
                }
            }
        }
    }
}
