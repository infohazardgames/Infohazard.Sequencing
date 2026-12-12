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

#if UNITY_EDITOR
using Cysharp.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Infohazard.Sequencing {
    /// <summary>
    /// When play mode is entered with a level already open, its objects exist before the startup sequence has loaded
    /// their saved state. This holds back physics (and so trigger events) until the level is ready for them.
    /// </summary>
    /// <remarks>
    /// Editor only. In a build, levels are always loaded by the startup sequence.
    /// </remarks>
    public static class OpenSceneStartupHold {
        private const string RequestedKey = "Infohazard.Sequencing.OpenSceneStartupHold.Requested";
        private const string HeldModeKey = "Infohazard.Sequencing.OpenSceneStartupHold.HeldMode";

        /// <summary>
        /// Hold physics the next time play mode is entered, until <see cref="Release"/> is called.
        /// </summary>
        public static void Request() => SessionState.SetBool(RequestedKey, true);

        /// <summary>
        /// Cancel any request, and restore physics if it's being held.
        /// </summary>
        public static void Release() {
            SessionState.EraseBool(RequestedKey);

            int mode = SessionState.GetInt(HeldModeKey, -1);
            if (mode < 0) return;

            // The simulation mode is a project setting, so it must always be put back.
            Physics.simulationMode = (SimulationMode)mode;
            SessionState.EraseInt(HeldModeKey);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void HoldIfRequested() {
            if (!SessionState.GetBool(RequestedKey, false)) return;

            SessionState.SetInt(HeldModeKey, (int)Physics.simulationMode);
            Physics.simulationMode = SimulationMode.Script;
            ReleaseWhenLevelIsReady().Forget();
        }

        private static async UniTaskVoid ReleaseWhenLevelIsReady() {
            await UniTask.WaitUntil(IsLevelReady);
            Release();
        }

        private static bool IsLevelReady() {
            LevelRoot level = LevelRoot.Current;
            if (!level || !level.Initialized) return false;

            return level is not PersistedLevelRoot persisted || persisted.ObjectsLoaded;
        }
    }
}
#endif
