using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AnswerCampus.Simulation.Tests
{
    // Thin entry points, see PlaythroughSimulationTests for why these go through reflection.
    // The logic is in Assets/Scripts/Simulation/HomeGameDayChecks.cs.
    public class HomeGameDayTests
    {
        [UnityTest] public IEnumerator Morning_ClockGoesToClass_MascotIsQuiet() => Run("Morning");
        [UnityTest] public IEnumerator GameAfternoon_ClockAndMascotGoToGame() => Run("GameAfternoon");
        [UnityTest] public IEnumerator NoGame_NothingRings() => Run("NoGame");
        [UnityTest] public IEnumerator Music_PlaysOnce_ThenDormMusicReturns() => Run("Music");

        private static IEnumerator Run(string check)
        {
            LogAssert.ignoreFailingMessages = true; // Steam isn't running; the checks throw instead
            var type = Type.GetType("AnswerCampus.Simulation.HomeGameDayChecks, Assembly-CSharp");
            Assert.IsNotNull(type, "HomeGameDayChecks not found in Assembly-CSharp.");
            return (IEnumerator)type.GetMethod(check, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
    }
}
