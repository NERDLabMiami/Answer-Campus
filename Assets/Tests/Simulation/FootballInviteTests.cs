using System;
using System.Reflection;
using NUnit.Framework;

namespace AnswerCampus.Simulation.Tests
{
    // Thin entry points, see PlaythroughSimulationTests for why these go through reflection.
    // The logic is in Assets/Scripts/Simulation/FootballInviteChecks.cs.
    public class FootballInviteTests
    {
        [Test] public void LatestActiveInviteWins() => Run("LatestActiveInviteWins");
        [Test] public void TwoActiveInvites() => Run("TwoActiveInvites");
        [Test] public void ActiveSeen_FallsBackToBleachers() => Run("ActiveSeen_FallsBackToBleachers");
        [Test] public void StaleNotInBleachers_RepeatableFallback() => Run("StaleNotInBleachers_RepeatableFallback");
        [Test] public void InviteMatchesItsGame() => Run("InviteMatchesItsGame");
        [Test] public void RecordedInvitesRoute() => Run("RecordedInvitesRoute");
        [Test] public void AtLastGameFollowsTheLastGame() => Run("AtLastGameFollowsTheLastGame");
        [Test] public void LastGameWasLastWeek() => Run("LastGameWasLastWeek");
        [Test] public void RivalAlwaysScheduledLast() => Run("RivalAlwaysScheduledLast");

        private static void Run(string check)
        {
            var type = Type.GetType("AnswerCampus.Simulation.FootballInviteChecks, Assembly-CSharp");
            Assert.IsNotNull(type, "FootballInviteChecks not found in Assembly-CSharp.");
            try { type.GetMethod(check, BindingFlags.Public | BindingFlags.Static).Invoke(null, null); }
            catch (TargetInvocationException e) { throw e.InnerException; }
        }
    }
}
