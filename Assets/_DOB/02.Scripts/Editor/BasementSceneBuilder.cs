// BasementSceneBuilder — 영업 조합의 Windows 시험 빌드 메뉴만 남은 에디터 도구.
// 호출자: 에디터 메뉴 'DOB/Basement/Windows 시험 빌드'. 호출: BuildPipeline.
// 씬은 씬 파일이 기준이다. 씬 생성 코드와 「연결 추가」 메뉴는 모두 적용이 끝나 2026-11-30에 지웠다(지난 버전은 Git 기록).
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DOB.Editor
{
    public static class BasementSceneBuilder
    {
        private const string Scenes = "Assets/_DOB/01.Scenes/";

        /// <summary>Title·Loading과 영업 조합(Basement·Restaurant·BasementUI)으로 Windows 시험 빌드를 만든다.</summary>
        [MenuItem("DOB/Basement/Windows 시험 빌드")]
        public static void BuildPreview()
        {
            string[] scenes = { DOB.Manager.SceneComposition.Title, "Loading", "Basement", DOB.Manager.BasementComposition.RestaurantScene, "BasementUI", DOB.Manager.BasementComposition.TutorialScene };
            const string output = "Builds/Basement/Basement.exe";
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(output));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes.Select(name => Scenes + name + ".unity").ToArray(),
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64
            });
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new InvalidOperationException("Basement 프리뷰 빌드 실패: " + report.summary.result);
            Debug.Log("DOB_BASEMENT_WINDOWS_BUILD_READY " + output);
        }
    }
}
