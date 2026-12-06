using System.IO;
using System.Linq;
using FantasyManager.Core;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FantasyManager.Editor
{
    /// <summary>
    /// Windows Player 빌드. 메뉴 <c>FantasyManager/Build/Windows Player</c> 또는 CLI
    /// <c>-executeMethod FantasyManager.Editor.BuildTool.BuildWindows</c>.
    /// 출력 = 저장소 밖 <c>../FantasyManager_Builds/v{bundleVersion}/{productName}.exe</c> (git에 섞이지 않게).
    /// 씬은 Build Settings의 켜진 씬, Addressables는 설정(Build Addressables on Player Build)대로 함께 빌드되고,
    /// 생성 데이터 검사(<see cref="GeneratedDataCheck"/>)는 빌드 전 콜백으로 자동 실행된다.
    /// </summary>
    public static class BuildTool
    {
        [MenuItem("FantasyManager/Build/Windows Player")]
        public static void BuildWindows()
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                Finish(false, "BuildTool: Build Settings에 켜진 씬이 없습니다.");
                return;
            }

            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            string outDir = Path.GetFullPath(Path.Combine(projectRoot, "..", "FantasyManager_Builds",
                "v" + PlayerSettings.bundleVersion));
            string exePath = Path.Combine(outDir, PlayerSettings.productName + ".exe");

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            });

            BuildSummary s = report.summary;
            bool ok = s.result == BuildResult.Succeeded;
            Finish(ok, ok
                ? $"BuildTool: 성공 — {exePath} ({s.totalSize / (1024 * 1024)} MB, {s.totalTime.TotalSeconds:0}s)"
                : $"BuildTool: 실패 — {s.result}, 오류 {s.totalErrors}개");
        }

        private static void Finish(bool ok, string message)
        {
            if (ok) Log.Info(message);
            else Log.Error(message);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
