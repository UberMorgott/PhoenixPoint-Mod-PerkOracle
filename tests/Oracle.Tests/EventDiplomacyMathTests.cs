using System;
using System.Collections.Generic;
using Morgott.Oracle;
using Xunit;

namespace Morgott.Oracle.Tests
{
    public class EventDiplomacyMathTests
    {
        private static readonly HashSet<string> SampleExcluded = new HashSet<string>(StringComparer.Ordinal)
        {
            "PROG_AN2",
            "Anu_Pissed1"
        };

        [Fact]
        public void Excluded_Event_Penalty_Is_Not_Doubled()
        {
            bool excluded = EventDiplomacyMath.IsPenaltyExcluded("PROG_AN2", SampleExcluded);
            Assert.True(excluded);

            int result = EventDiplomacyMath.Compute(
                raw: -10,
                isPhoenix: true,
                diplomaticPenalties: true,
                penaltyExcluded: excluded,
                rookieDifficulty: false,
                voidOmen2: false,
                voidOmen8: false);

            Assert.Equal(-10, result);
        }

        [Fact]
        public void NonExcluded_Event_Penalty_Is_Doubled()
        {
            bool excluded = EventDiplomacyMath.IsPenaltyExcluded("RANDOM_HAVEN_EVENT", SampleExcluded);
            Assert.False(excluded);

            int result = EventDiplomacyMath.Compute(
                raw: -10,
                isPhoenix: true,
                diplomaticPenalties: true,
                penaltyExcluded: excluded,
                rookieDifficulty: false,
                voidOmen2: false,
                voidOmen8: false);

            Assert.Equal(-20, result);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        public void Null_Or_Empty_EventId_Fails_Open_And_Doubles(string eventId)
        {
            bool excluded = EventDiplomacyMath.IsPenaltyExcluded(eventId, SampleExcluded);
            Assert.False(excluded);

            int result = EventDiplomacyMath.Compute(
                raw: -5,
                isPhoenix: true,
                diplomaticPenalties: true,
                penaltyExcluded: excluded,
                rookieDifficulty: false,
                voidOmen2: false,
                voidOmen8: false);

            Assert.Equal(-10, result);
        }

        [Fact]
        public void Null_Exclusion_Set_Fails_Open()
        {
            Assert.False(EventDiplomacyMath.IsPenaltyExcluded("PROG_AN2", null));
        }

        [Fact]
        public void Excluded_Event_Still_Stacks_With_VO2()
        {
            // Excluded skips step 1 (-5 stays -5), then VO#2 halves via CeilToInt(-5 * 0.5f) = -2.
            int excludedResult = EventDiplomacyMath.Compute(
                raw: -5,
                isPhoenix: true,
                diplomaticPenalties: true,
                penaltyExcluded: true,
                rookieDifficulty: false,
                voidOmen2: true,
                voidOmen8: false);

            // Non-excluded doubles in step 1 (-5 -> -10), then VO#2 halves (-10 * 0.5f = -5).
            int normalResult = EventDiplomacyMath.Compute(
                raw: -5,
                isPhoenix: true,
                diplomaticPenalties: true,
                penaltyExcluded: false,
                rookieDifficulty: false,
                voidOmen2: true,
                voidOmen8: false);

            Assert.Equal(-2, excludedResult);
            Assert.Equal(-5, normalResult);
        }

        [Fact]
        public void Rookie_Difficulty_Doubles_Phoenix_Reward_And_Stacks_With_VO2()
        {
            // Positive Phoenix reward unaffected by diplomaticPenalties, doubled by Rookie (+4 -> +8), halved by VO#2 (+4).
            int withVo2 = EventDiplomacyMath.Compute(
                raw: 4,
                isPhoenix: true,
                diplomaticPenalties: true,
                penaltyExcluded: false,
                rookieDifficulty: true,
                voidOmen2: true,
                voidOmen8: false);

            int rookieOnly = EventDiplomacyMath.Compute(
                raw: 4,
                isPhoenix: true,
                diplomaticPenalties: true,
                penaltyExcluded: false,
                rookieDifficulty: true,
                voidOmen2: false,
                voidOmen8: false);

            Assert.Equal(4, withVo2);
            Assert.Equal(8, rookieOnly);
        }

        [Fact]
        public void VO8_Scales_NonPhoenix_Penalty_After_VO2()
        {
            // Non-Phoenix penalty skips step 1 & 2, VO#2: CeilToInt(-6 * 0.5f) = -3, VO#8: RoundToInt(-3 * 1.5f) = -4 (round-to-even).
            int stacked = EventDiplomacyMath.Compute(
                raw: -6,
                isPhoenix: false,
                diplomaticPenalties: true,
                penaltyExcluded: false,
                rookieDifficulty: true,
                voidOmen2: true,
                voidOmen8: true);

            // VO#8 only on -5: RoundToInt(-5 * 1.5f) = -8 (round-to-even).
            int vo8Only = EventDiplomacyMath.Compute(
                raw: -5,
                isPhoenix: false,
                diplomaticPenalties: true,
                penaltyExcluded: false,
                rookieDifficulty: false,
                voidOmen2: false,
                voidOmen8: true);

            // Phoenix penalty does NOT trigger VO#8.
            int phoenixIgnoresVo8 = EventDiplomacyMath.Compute(
                raw: -5,
                isPhoenix: true,
                diplomaticPenalties: false,
                penaltyExcluded: false,
                rookieDifficulty: false,
                voidOmen2: false,
                voidOmen8: true);

            Assert.Equal(-4, stacked);
            Assert.Equal(-8, vo8Only);
            Assert.Equal(-5, phoenixIgnoresVo8);
        }
    }
}
