using System;
using System.Reflection;
using NUnit.Framework;

namespace AnswerCampus.Simulation.Tests
{
    // Thin entry points, see PlaythroughSimulationTests for why these go through reflection.
    // The logic is in Assets/Scripts/Simulation/FivePositionsReplacementChecks.cs.
    public class FivePositionsReplacementTests
    {
        [Test] public void PlacedLettersNeverReturn() => Run("PlacedLettersNeverReturn");
        [Test] public void WrongLettersNeverRepeat() => Run("WrongLettersNeverRepeat");
        [Test] public void GuaranteeForcesCorrect() => Run("GuaranteeForcesCorrect");
        [Test] public void CorrectArrivesWithinGuarantee() => Run("CorrectArrivesWithinGuarantee");
        [Test] public void DuplicateLettersRespected() => Run("DuplicateLettersRespected");

        private static void Run(string check)
        {
            var type = Type.GetType("AnswerCampus.Simulation.FivePositionsReplacementChecks, Assembly-CSharp");
            Assert.IsNotNull(type, "FivePositionsReplacementChecks not found in Assembly-CSharp.");
            try
            {
                type.GetMethod(check, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException ?? e;
            }
        }
    }
}
