#if UNITY_EDITOR
using System;
using System.Collections.Generic;

namespace AnswerCampus.Simulation
{
    // Checks for FivePositionsGameManager.ChooseReplacementLetter (which letter drops into a
    // column after a wrong one), run by FivePositionsReplacementTests in Assets/Tests/Simulation.
    // Each throws on failure.
    public static class FivePositionsReplacementChecks
    {
        private const int Draws = 10000;

        private static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception("Check failed: " + what);
        }

        private static char Choose(string word, bool[] filled, int col, List<char> wrong, int misses,
                                   float correctChance, float decoyChance, int guaranteeAfter, Random rng)
            => FivePositionsGameManager.ChooseReplacementLetter(
                word.ToCharArray(), filled, col, wrong, misses,
                correctChance, decoyChance, guaranteeAfter,
                () => (float)rng.NextDouble(), (min, max) => rng.Next(min, max));

        // The reported bug: MORAL with _ORAL placed must never offer O, R, A or L again.
        public static void PlacedLettersNeverReturn()
        {
            var rng = new Random(1);
            var filled = new[] { false, true, true, true, true };
            for (int n = 0; n < Draws; n++)
            {
                char c = Choose("moral", filled, 0, new List<char>(), 0, 0.3f, 0.35f, 3, rng);
                Check("oral".IndexOf(c) < 0, $"_ORAL offered already-placed letter '{c}'");
            }
        }

        // A letter already wrong in this column this word never comes back.
        public static void WrongLettersNeverRepeat()
        {
            var rng = new Random(2);
            var filled = new[] { false, false, false, false, false };
            var wrong = new List<char> { 'r', 'x', 'q' };
            for (int n = 0; n < Draws; n++)
            {
                char c = Choose("moral", filled, 0, wrong, 2, 0.3f, 0.35f, 99, rng);
                Check(!wrong.Contains(c), $"repeated wrong letter '{c}'");
            }
        }

        // Once misses reach the guarantee, it's always the correct letter, even at 0% correct chance.
        public static void GuaranteeForcesCorrect()
        {
            var rng = new Random(3);
            var filled = new[] { false, true, true, true, true };
            for (int n = 0; n < Draws; n++)
                Check(Choose("moral", filled, 0, new List<char>(), 3, 0f, 0.35f, 3, rng) == 'm',
                      "guarantee did not force 'm'");
        }

        // Simulates a column taking wrong letters (each recorded, as the game does) and checks
        // the correct one always arrives within guaranteeAfter + 1 drops, for every column.
        public static void CorrectArrivesWithinGuarantee()
        {
            var rng = new Random(4);
            const int guaranteeAfter = 3;
            foreach (string word in new[] { "moral", "level", "eerie" })
            {
                for (int col = 0; col < 5; col++)
                {
                    for (int trial = 0; trial < 2000; trial++)
                    {
                        var filled = new bool[5];
                        for (int i = 0; i < 5; i++) filled[i] = i != col && rng.NextDouble() < 0.5;
                        var wrong = new List<char>();
                        int misses = 0, drops = 0;
                        char c;
                        do
                        {
                            c = Choose(word, filled, col, wrong, misses, 0.1f, 0.35f, guaranteeAfter, rng);
                            drops++;
                            if (c != word[col]) { misses++; if (!wrong.Contains(c)) wrong.Add(c); }
                        } while (c != word[col] && drops <= guaranteeAfter + 1);
                        Check(c == word[col], $"{word} col {col}: correct letter didn't arrive within {guaranteeAfter + 1} drops");
                    }
                }
            }
        }

        // Duplicate letters: for "level" with only columns 0 and 1 open, column 0 (l) may get
        // 'e' (still needed at column 1) or a decoy, never 'v' (placed) or another 'l' as a wrong letter.
        public static void DuplicateLettersRespected()
        {
            var rng = new Random(5);
            var filled = new[] { false, false, true, true, true };
            bool sawE = false;
            for (int n = 0; n < Draws; n++)
            {
                char c = Choose("level", filled, 0, new List<char>(), 0, 0f, 0.35f, 99, rng);
                Check(c != 'v', "offered placed letter 'v'");
                Check(c != 'l', "offered the correct letter at 0% correct chance with options left");
                if (c == 'e') sawE = true;
                else Check("level".IndexOf(c) < 0, $"offered '{c}', which is neither unplaced nor a decoy");
            }
            Check(sawE, "never offered the still-needed 'e'");
        }
    }
}
#endif
