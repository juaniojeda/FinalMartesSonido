using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace GuardianesDelUmbral
{
    // Only the isolated scene needs a stand-in for the forest's sky, sun and player camera.
    [InitializeOnLoad]
    static class GuardianFinalePreview
    {
        const string ScenePath = GuardianSceneBuilder.Root + "/Scenes/ConcilioDelAlba.unity";
        const string FrameMenu = "Guardianes/Encuadrar el Concilio";
        static GameObject rig;
        static Camera preview;
        static CouncilNight night;
        static Transform arrival;

        static GuardianFinalePreview()
        {
            EditorSceneManager.sceneOpened += (_, __) => QueueRefresh();
            EditorSceneManager.sceneClosed += _ => QueueRefresh();
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) Clear();
                if (state == PlayModeStateChange.EnteredEditMode) QueueRefresh();
            };
            AssemblyReloadEvents.beforeAssemblyReload += Clear;
            EditorApplication.quitting += Clear;
            SceneView.duringSceneGui += FollowEntrance;
            QueueRefresh();
        }

        static void QueueRefresh()
        {
            EditorApplication.delayCall -= Refresh;
            EditorApplication.delayCall += Refresh;
        }

        static void Clear()
        {
            night?.Dispose();
            night = null;
            if (rig) Object.DestroyImmediate(rig);
            rig = null;
            preview = null;
            arrival = null;
        }

        static GuardianFinale FindCouncil()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return null;
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
                if (root.TryGetComponent<GuardianFinale>(out var finale)) return finale;
            return null;
        }

        static void Refresh()
        {
            Clear();
            var finale = FindCouncil();
            if (!finale || !finale.arrival || SceneManager.sceneCount != 1) return;
            arrival = finale.arrival;
            rig = EditorUtility.CreateGameObjectWithHideFlags("Vista del Concilio", HideFlags.HideAndDontSave);
            var volume = rig.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10;
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(
                GuardianSceneBuilder.Root + "/Settings/Atardecer del umbral.asset");
            night = new CouncilNight(rig.transform);
            Moon("Luna", new Vector3(30, -38, 0), LightShadows.Soft);
            Moon("Cielo", new Vector3(62, 155, 0), LightShadows.None);
            if (Camera.allCamerasCount == 0)
            {
                var eye = EditorUtility.CreateGameObjectWithHideFlags("Entrada", HideFlags.HideAndDontSave);
                eye.transform.SetParent(rig.transform, false);
                preview = eye.AddComponent<Camera>();
                preview.nearClipPlane = .06f;
                preview.farClipPlane = 230;
                eye.AddComponent<HDAdditionalCameraData>();
                FollowEntrance(null);
            }
            Frame(arrival);
            EditorApplication.QueuePlayerLoopUpdate();
        }

        static void Moon(string name, Vector3 rotation, LightShadows shadows)
        {
            var go = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave);
            go.transform.SetParent(rig.transform, false);
            go.transform.rotation = Quaternion.Euler(rotation);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            go.AddComponent<HDAdditionalLightData>();
            light.shadows = shadows;
            light.lightUnit = LightUnit.Lux;
            CouncilNight.Moonlight(light);
        }

        static void FollowEntrance(SceneView view)
        {
            if (!arrival || !preview) return;
            Vector3 eye = arrival.position + Vector3.up * 1.65f;
            Vector3 target = arrival.position + new Vector3(0, 6.8f, 16);
            var rotation = Quaternion.LookRotation(target - eye);
            if (preview.transform.position != eye || preview.transform.rotation != rotation)
                preview.transform.SetPositionAndRotation(eye, rotation);
            float fov = Mathf.Max(52, Camera.HorizontalToVerticalFieldOfView(77, preview.aspect));
            if (!Mathf.Approximately(preview.fieldOfView, fov)) preview.fieldOfView = fov;
        }

        [MenuItem(FrameMenu, true)]
        static bool CanFrame() => FindCouncil();

        [MenuItem(FrameMenu)]
        static void FrameCouncil()
        {
            var finale = FindCouncil();
            if (!finale || !finale.arrival) return;
            Selection.activeGameObject = finale.gameObject;
            Frame(finale.arrival);
        }

        static void Frame(Transform entrance)
        {
            var view = SceneView.lastActiveSceneView;
            if (!view) return;
            var pivot = entrance.position + new Vector3(0, 6.8f, 16);
            view.orthographic = false;
            view.sceneLighting = true;
            view.sceneViewState.showSkybox = true;
            view.LookAtDirect(pivot, Quaternion.LookRotation(new Vector3(0, 5.15f, 16)), 10.5f);
            view.Repaint();
        }
    }
}
