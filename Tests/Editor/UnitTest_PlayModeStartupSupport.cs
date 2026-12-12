// This file is part of the Infohazard.Sequencing package.
// Copyright (c) 2026-present Val Miller (Infohazard Games).

using System;
using System.Collections.Generic;
using System.Linq;
using Infohazard.Core;
using NUnit.Framework;
using UnityEngine;

namespace Infohazard.Sequencing.Tests.Editor {
    /// <summary>
    /// With scene reload disabled for entering play mode, components that run in edit mode don't get Awake,
    /// OnEnable or Start again. Each one must either implement <see cref="IPlayModeStartup"/> or have been checked
    /// and found not to need it.
    /// </summary>
    public class UnitTest_PlayModeStartupSupport {
        // Components that behave the same in edit mode and play mode, so they need nothing when play mode starts.
        private static readonly HashSet<string> NeedNothing = new() {
        };

        [Test]
        public void EveryEditModeComponent_ImplementsPlayModeStartupOrIsReviewed() {
            List<string> missing = typeof(PersistedGameObject).Assembly.GetTypes()
                .Where(t => typeof(MonoBehaviour).IsAssignableFrom(t) && !t.IsAbstract)
                .Where(t => Attribute.IsDefined(t, typeof(ExecuteAlways), true) ||
                            Attribute.IsDefined(t, typeof(ExecuteInEditMode), true))
                .Where(t => !typeof(IPlayModeStartup).IsAssignableFrom(t) && !NeedNothing.Contains(t.Name))
                .Select(t => t.FullName)
                .ToList();

            Assert.IsEmpty(missing,
                           "These run in edit mode, so they must implement IPlayModeStartup (or be added to " +
                           "NeedNothing if they behave the same when playing): " + string.Join(", ", missing));
        }

        [Test]
        public void ReviewedList_OnlyHasEditModeComponentsThatDoNotImplementTheInterface() {
            Dictionary<string, Type> types = typeof(PersistedGameObject).Assembly.GetTypes()
                .Where(t => typeof(MonoBehaviour).IsAssignableFrom(t))
                .GroupBy(t => t.Name)
                .ToDictionary(g => g.Key, g => g.First());

            foreach (string name in NeedNothing) {
                Assert.IsTrue(types.TryGetValue(name, out Type type), $"{name} no longer exists, remove it from NeedNothing.");
                Assert.IsFalse(typeof(IPlayModeStartup).IsAssignableFrom(type),
                               $"{name} implements IPlayModeStartup, remove it from NeedNothing.");
            }
        }
    }
}
