using UnityEditor;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Pins the import settings of every KayKit model/animation FBX in code instead of the
    /// Inspector (hero-visuals §3.2): a re-import or a newly added KayKit pack keeps the same
    /// settings. Only assigns when a value differs, so it can never cause an endless reimport.
    /// </summary>
    public sealed class KayKitImportPostprocessor : AssetPostprocessor
    {
        public const string Root = "Assets/_Project/Art/Characters/KayKit/";
        private const string ModelsFolder = Root + "Models/";
        private const string PropsFolder = Root + "Props/";
        private const string AnimationsFolder = Root + "Animations/";

        // Bump when the rules below change so already-imported assets get re-processed.
        public override uint GetVersion() => 1;

        private void OnPreprocessModel()
        {
            if (!IsKayKitPath(assetPath)) return;
            if (assetImporter is not ModelImporter importer) return;

            bool isAnimation = assetPath.StartsWith(AnimationsFolder);
            bool isStatic = assetPath.StartsWith(ModelsFolder) || assetPath.StartsWith(PropsFolder);
            if (!isAnimation && !isStatic) return;

            // Q2 = Generic: models and clips share Rig_Medium (same bone names), no retarget needed.
            if (importer.animationType != ModelImporterAnimationType.Generic)
                importer.animationType = ModelImporterAnimationType.Generic;
            if (importer.importCameras) importer.importCameras = false;
            if (importer.importLights) importer.importLights = false;

            bool wantAnimation = isAnimation;
            if (importer.importAnimation != wantAnimation) importer.importAnimation = wantAnimation;

            // Keep every transform: `handslot.r/.l` are empty bones that the prop attach code looks up by name.
            if (importer.optimizeGameObjects) importer.optimizeGameObjects = false;
        }

        private void OnPreprocessAnimation()
        {
            if (!IsKayKitPath(assetPath) || !assetPath.StartsWith(AnimationsFolder)) return;
            if (assetImporter is not ModelImporter importer) return;

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;

            bool changed = false;
            for (int i = 0; i < clips.Length; i++)
            {
                bool loop = IsLoopClip(clips[i].name);
                if (clips[i].loopTime == loop) continue;
                clips[i].loopTime = loop;
                changed = true;
            }
            if (changed) importer.clipAnimations = clips;
        }

        private static bool IsKayKitPath(string path) => path.StartsWith(Root);

        /// <summary>Loop list of hero-visuals §3.2: Idle_*, Walking_*, Running_*, *_Idle, Melee_Blocking, Ranged_Bow_Aiming_Idle.</summary>
        public static bool IsLoopClip(string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return false;
            return clipName.StartsWith("Idle_")
                || clipName.StartsWith("Walking_")
                || clipName.StartsWith("Running_")
                || clipName.EndsWith("_Idle")
                || clipName == "Melee_Blocking"
                || clipName == "Ranged_Bow_Aiming_Idle";
        }
    }
}
