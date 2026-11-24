using System;
using System.Collections;
using System.Collections.Generic;
using CodexFramework.CodexEcsUnityIntegration;
using CodexFramework.Gameplay.UI;
using CodexFramework.Helpers;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CodexFramework.Scenes
{
    [Serializable]
    public struct SceneEntry
    {
        public string ScenePath;
    }

    public sealed class SceneEntryComparer : IEqualityComparer<SceneEntry>
    {
        public static readonly SceneEntryComparer Instance = new();

        public bool Equals(SceneEntry x, SceneEntry y) => x.ScenePath == y.ScenePath;

        public int GetHashCode(SceneEntry obj) =>
            obj.ScenePath != null ? obj.ScenePath.GetHashCode() : 0;
    }
    
    public static partial class SceneHelper
    {
        private const float _minLoadTime = 0.0f;

        // Cross-assembly extension point: other projects can subscribe to these.
        public static event Action<string> SceneLoadStarted;
        public static event Action<string> SceneLoadCompleted;
        public static Func<string, bool> PreparesContentAfterActivation { get; set; }
        /// <summary>
        /// While true for the loading scene, a scene that has finished loading in the background stays inactive,
        /// so its Awake/Start and the old scene's unload don't hitch whatever is still playing on screen.
        /// </summary>
        public static Func<string, bool> HoldsActivation { get; set; }

        // In-assembly extension point (compile-time, zero cost if unimplemented).
        static partial void OnSceneLoadStarted(string name);
        static partial void OnSceneLoadCompleted(string name);

        public static void ResetScene() => LoadScene(SceneManager.GetActiveScene().path);

        private static bool _loadStarted;

        public static void LoadScene(SceneEntry scene, LoadSceneMode loadMode = LoadSceneMode.Single,
            Action<string> onLoadComplete = null)
        {
            LoadScene(scene.ScenePath, loadMode, onLoadComplete);
        }
        
        public static void LoadScene(string name, LoadSceneMode loadMode = LoadSceneMode.Single, Action<string> onLoadComplete = null)
        {
            if (_loadStarted)
                return;
            
            _loadStarted = true;

            OnSceneLoadStarted(name);
            SceneLoadStarted?.Invoke(name);

            CoroutineRunner.Instance.StartCoroutine(LoadSceneRoutine(name, _minLoadTime, loadMode, onLoadComplete));
        }

        private static IEnumerator LoadSceneRoutine(string levelName, float minLoadTime,
            LoadSceneMode loadMode = LoadSceneMode.Single, Action<string> onLoadComplete = null)
        {
            if (ECSPipelineController.IsCreated)
                ECSPipelineController.Instance.Pause();
            var loadingScreen = LoadingScreen.Instance;
            loadingScreen.Show(levelName);
            yield return null;

            var asyncOp = SceneManager.LoadSceneAsync(levelName, loadMode);
            asyncOp.allowSceneActivation = false;

            while (minLoadTime > 0 || asyncOp.progress < 0.9f)
            {
                minLoadTime -= Time.unscaledDeltaTime;
                loadingScreen.SetProgress(asyncOp.progress / 0.9f);
                yield return null;
            }

            loadingScreen.SetProgress(1f);
            if (PreparesContentAfterActivation?.Invoke(levelName) != true)
            {
                loadingScreen.CompleteLoading();
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                yield return new WaitUntil(() => loadingScreen.ContinueRequested);
            }
            while (HoldsActivation?.Invoke(levelName) == true) yield return null;
            asyncOp.allowSceneActivation = true;
            asyncOp.completed += _ =>
            {
                _loadStarted = false;
                onLoadComplete?.Invoke(levelName);
                OnSceneLoadCompleted(levelName);
                SceneLoadCompleted?.Invoke(levelName);
                Time.timeScale = 1.0f;
            };
        }

        public static bool IsSceneLoaded(string name) => SceneManager.GetSceneByName(name).isLoaded;
    }
}
