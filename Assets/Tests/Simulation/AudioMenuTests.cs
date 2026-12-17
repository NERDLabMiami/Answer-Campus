using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AnswerCampus.Simulation.Tests
{
    // Thin entry points, see PlaythroughSimulationTests for why these go through reflection.
    // The logic is in Assets/Scripts/Simulation/AudioMenuChecks.cs.
    public class AudioMenuTests
    {
        [UnityTest] public IEnumerator Volume_ReachesFmod_AndSurvivesNewGame() => Run("Volume");
        [UnityTest] public IEnumerator ConversationMusic_ReplacesAndRestoresLocationMusic() => Run("ConversationMusic");
        [UnityTest] public IEnumerator Menu_DoesNotDisturbTheStory() => Run("Menu");

        private static IEnumerator Run(string check)
        {
            LogAssert.ignoreFailingMessages = true; // Steam isn't running; the checks throw instead
            var type = Type.GetType("AnswerCampus.Simulation.AudioMenuChecks, Assembly-CSharp");
            Assert.IsNotNull(type, "AudioMenuChecks not found in Assembly-CSharp.");
            return (IEnumerator)type.GetMethod(check, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
    }
}
