using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AnswerCampus.Simulation.Tests
{
    // Thin entry points, see PlaythroughSimulationTests for why these go through reflection.
    // The logic is in Assets/Scripts/Simulation/PhoneNotificationChecks.cs.
    public class PhoneNotificationTests
    {
        [UnityTest] public IEnumerator ReadMessages_DoNotAskAgain() => Run("ReadMessages");
        [UnityTest] public IEnumerator QuitToHome_KeepsSeenThingsSeen() => Run("QuitToHome");
        [UnityTest] public IEnumerator RepeatedNodes_AlertOnce() => Run("RepeatedNodes");

        private static IEnumerator Run(string check)
        {
            LogAssert.ignoreFailingMessages = true; // Steam isn't running; the checks throw instead
            var type = Type.GetType("AnswerCampus.Simulation.PhoneNotificationChecks, Assembly-CSharp");
            Assert.IsNotNull(type, "PhoneNotificationChecks not found in Assembly-CSharp.");
            return (IEnumerator)type.GetMethod(check, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
    }
}
