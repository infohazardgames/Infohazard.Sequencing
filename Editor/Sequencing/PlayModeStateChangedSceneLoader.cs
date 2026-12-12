// The MIT License (MIT)
// 
// Copyright (c) 2026-present Val Miller
// 
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
// 
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
// 
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using System;
using System.Collections.Generic;
using System.Linq;
using Infohazard.Sequencing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Infohazard.Sequencing.Editor {
    [InitializeOnLoad]
    public static class PlayModeStateChangedSceneLoader {
        private const string SceneSetupKey = "Infohazard.Sequencing.SceneSetupBeforePlay";

        static PlayModeStateChangedSceneLoader() {
            if (!SequencingEditorPrefs.AutoLoadScene0InEditor) return;
            EditorApplication.playModeStateChanged -= EditorApplication_PlayModeStateChanged;
            EditorApplication.playModeStateChanged += EditorApplication_PlayModeStateChanged;
        }

        private static void EditorApplication_PlayModeStateChanged(PlayModeStateChange mode) {
            if (!SequencingEditorPrefs.AutoLoadScene0InEditor) return;

            // The Unity Test Framework enters play mode from a temporary scene for PlayMode tests.
            // Replacing it with scene 0 would break the test run.
            if (SceneManager.GetActiveScene().path.StartsWith("Assets/InitTestScene")) return;

            if (mode == PlayModeStateChange.ExitingEditMode) {
                LoadFromInitialScene(true);
            } else if (mode == PlayModeStateChange.EnteredEditMode) {
                ReloadEditingScenes();
            }
        }

        public static void LoadFromInitialScene(bool loadAllOpenRegions) {
            EditorSceneManager.SaveOpenScenes();
            RecordOpenScenes(loadAllOpenRegions);
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path, OpenSceneMode.Single);
        }

        /// <summary>
        /// Whether the initial scene and exactly one level are loaded, so play mode can use them as they are.
        /// </summary>
        public static bool CanPlayFromOpenScenes() {
            EditorBuildSettingsScene[] buildScenes = EditorBuildSettings.scenes;
            if (buildScenes.Length == 0 || !IsLoaded(buildScenes[0].path)) return false;

            LevelManifest manifest = LevelManifest.Instance;
            return manifest && manifest.Levels.Count(level => IsLoaded(level.Scene.Path)) == 1;
        }

        /// <summary>
        /// Prepare the open scenes for entering play mode without switching to the initial scene.
        /// Call when exiting edit mode, and only if <see cref="CanPlayFromOpenScenes"/>.
        /// </summary>
        /// <param name="loadAllOpenRegions">
        /// True to play with the open regions, false to play with the level's initial regions. Initial regions that
        /// are already open are reused, and other regions are closed until play mode ends.
        /// </param>
        public static void PlayFromOpenScenes(bool loadAllOpenRegions) {
            RecordOpenScenes(loadAllOpenRegions);
            SessionState.SetString(SceneSetupKey, JsonUtility.ToJson(SceneSetupRecord.Capture()));
            OpenSceneStartupHold.Request();

            // The initial scene has to come first and be active, so that its services exist before anything in the
            // level wakes up.
            Scene initialScene = SceneManager.GetSceneByPath(EditorBuildSettings.scenes[0].path);
            if (SceneManager.GetSceneAt(0) != initialScene) {
                EditorSceneManager.MoveSceneBefore(initialScene, SceneManager.GetSceneAt(0));
            }

            SceneManager.SetActiveScene(initialScene);

            LevelManifestLevelEntry level =
                LevelManifest.Instance.Levels.First(entry => IsLoaded(entry.Scene.Path));
            HashSet<int> initialRegions = new HashSet<int>(level.GetInitialRegions());

            foreach (LevelManifestRegionEntry region in level.Regions) {
                Scene scene = SceneManager.GetSceneByPath(region.Scene.Path);
                if (!scene.IsValid()) continue;

                bool keep = scene.isLoaded &&
                            (loadAllOpenRegions || region.AlwaysLoaded || initialRegions.Contains(region.RegionID));
                if (keep) continue;

                if (scene.isDirty) EditorSceneManager.SaveScene(scene);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        /// <summary>
        /// Put the open scenes back how they were before <see cref="PlayFromOpenScenes"/>.
        /// Does nothing if it wasn't called.
        /// </summary>
        public static void RestoreAfterPlayingFromOpenScenes() {
            string json = SessionState.GetString(SceneSetupKey, string.Empty);
            if (string.IsNullOrEmpty(json)) return;

            SessionState.EraseString(SceneSetupKey);
            OpenSceneStartupHold.Release();
            JsonUtility.FromJson<SceneSetupRecord>(json).Restore();
        }

        private static bool IsLoaded(string scenePath) => SceneManager.GetSceneByPath(scenePath).isLoaded;

        private static void RecordOpenScenes(bool loadAllOpenRegions) {
            EditorPrefs.SetString("ActiveScene", SceneManager.GetActiveScene().path);
            EditorPrefs.SetInt("OpenSceneCount", SceneManager.sceneCount);
            for (int i = 0; i < SceneManager.sceneCount; i++) {
                Scene scene = SceneManager.GetSceneAt(i);
                EditorPrefs.SetString($"OpenScenes[{i}].name", scene.path);
                EditorPrefs.SetBool($"OpenScenes[{i}].loaded", scene.isLoaded);
            }

            EditorPrefs.SetInt("OpenLevel", -1);
            foreach (LevelManifestLevelEntry level in LevelManifest.Instance.Levels) {
                bool isLoaded = SceneManager.GetSceneByPath(level.Scene.Path).isLoaded;
                foreach (LevelManifestRegionEntry region in level.Regions) {
                    bool isRegionLoaded = SceneManager.GetSceneByPath(region.Scene.Path).isLoaded;
                    EditorPrefs.SetBool($"OpenLevelRegions[{region.RegionID}].loaded", isRegionLoaded && loadAllOpenRegions);
                    if (isRegionLoaded) isLoaded = true;
                }

                if (isLoaded) {
                    EditorPrefs.SetInt("OpenLevel", level.LevelID);
                    break;
                }
            }
        }

        public static void ReloadEditingScenes() {
            int count = EditorPrefs.GetInt("OpenSceneCount", 0);

            for (int i = 0; i < count; i++) {
                string name = EditorPrefs.GetString($"OpenScenes[{i}].name", null);
                bool isLoaded = EditorPrefs.GetBool($"OpenScenes[{i}].loaded", true);
                if (string.IsNullOrEmpty(name)) continue;

                // Use the returned scene: GetSceneByName doesn't accept a full path, so it couldn't find the scene
                // to close again.
                Scene openedScene =
                    EditorSceneManager.OpenScene(name, i == 0 ? OpenSceneMode.Single : OpenSceneMode.Additive);
                if (!isLoaded) {
                    EditorSceneManager.CloseScene(openedScene, false);
                }
            }

            SceneManager.SetActiveScene(SceneManager.GetSceneByPath(EditorPrefs.GetString("ActiveScene", null)));
        }

        /// <summary>
        /// The order and state of the open scenes. Restoring it leaves scenes that are still open untouched.
        /// </summary>
        [Serializable]
        private class SceneSetupRecord {
            [SerializeField] private List<Entry> _scenes = new List<Entry>();
            [SerializeField] private string _activeScene;

            public static SceneSetupRecord Capture() {
                SceneSetupRecord record = new SceneSetupRecord {
                    _activeScene = SceneManager.GetActiveScene().path,
                };

                for (int i = 0; i < SceneManager.sceneCount; i++) {
                    Scene scene = SceneManager.GetSceneAt(i);
                    // Untitled scenes can't be reopened.
                    if (string.IsNullOrEmpty(scene.path)) continue;
                    record._scenes.Add(new Entry { Path = scene.path, Loaded = scene.isLoaded });
                }

                return record;
            }

            public void Restore() {
                for (int i = 0; i < _scenes.Count; i++) {
                    Scene scene = SceneManager.GetSceneByPath(_scenes[i].Path);
                    if (!scene.IsValid()) {
                        scene = EditorSceneManager.OpenScene(
                            _scenes[i].Path,
                            _scenes[i].Loaded ? OpenSceneMode.Additive : OpenSceneMode.AdditiveWithoutLoading);
                    }

                    // Every scene before this one is already in place.
                    Scene current = SceneManager.GetSceneAt(i);
                    if (current != scene) EditorSceneManager.MoveSceneBefore(scene, current);
                }

                Scene activeScene = SceneManager.GetSceneByPath(_activeScene);
                if (activeScene.isLoaded) SceneManager.SetActiveScene(activeScene);
            }

            [Serializable]
            private struct Entry {
                public string Path;
                public bool Loaded;
            }
        }
    }
}
