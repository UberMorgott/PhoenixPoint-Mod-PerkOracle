using System;
using System.Collections.Generic;
using System.Reflection;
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

        // Mirrors TFTV.TFTVSpecialDifficulties -> OnGeoscape -> patch -> private static readonly List<string> ExcludedEventsDiplomacyPenalty.
        private static class FakeSpecialDifficultiesValid
        {
            internal static class OnGeoscape
            {
                public static class TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch
                {
#pragma warning disable IDE0052 // Read via reflection by TryReadExcludedEvents.
                    private static readonly List<string> ExcludedEventsDiplomacyPenalty = new List<string>
                    {
                        "PROG_AN2",
                        "PROG_PU2_CHOICE3EVENT",
                        "",
                        null
                    };
#pragma warning restore IDE0052
                }
            }
        }

        private static class FakeSpecialDifficultiesMissingField
        {
            internal static class OnGeoscape
            {
                public static class TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch
                {
                }
            }
        }

        private static class FakeSpecialDifficultiesNullValue
        {
            internal static class OnGeoscape
            {
                public static class TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch
                {
#pragma warning disable CS0414, IDE0052 // Read via reflection by TryReadExcludedEvents.
                    private static readonly List<string> ExcludedEventsDiplomacyPenalty = null;
#pragma warning restore CS0414, IDE0052
                }
            }
        }

        private static class FakeSpecialDifficultiesThrowingCtor
        {
            internal static class OnGeoscape
            {
                public static class TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch
                {
                    static TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch()
                    {
                        throw new InvalidOperationException("simulated transient static init failure");
                    }

#pragma warning disable IDE0052
                    private static readonly List<string> ExcludedEventsDiplomacyPenalty = new List<string> { "PROG_AN2" };
#pragma warning restore IDE0052
                }
            }
        }

        private sealed class ThrowingEnumerable : IEnumerable<string>
        {
            private readonly Exception _exception;

            public ThrowingEnumerable(Exception exception)
            {
                _exception = exception;
            }

            public IEnumerator<string> GetEnumerator()
            {
                throw _exception;
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
            {
                return GetEnumerator();
            }
        }

        private static class FakeSpecialDifficultiesDirectTypeInit
        {
            internal static class OnGeoscape
            {
                public static class TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch
                {
#pragma warning disable IDE0052 // Read via reflection by TryReadExcludedEvents.
                    private static readonly IEnumerable<string> ExcludedEventsDiplomacyPenalty =
                        new ThrowingEnumerable(new TypeInitializationException("FakeType", new InvalidOperationException("direct cctor failure")));
#pragma warning restore IDE0052
                }
            }
        }

        private static class FakeSpecialDifficultiesRecoverableFailure
        {
            internal static class OnGeoscape
            {
                public static class TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch
                {
#pragma warning disable IDE0052 // Read via reflection by TryReadExcludedEvents.
                    private static readonly IEnumerable<string> ExcludedEventsDiplomacyPenalty =
                        new ThrowingEnumerable(new InvalidOperationException("transient enumeration failure"));
#pragma warning restore IDE0052
                }
            }
        }

        [Fact]
        public void TryReadExcludedEvents_Reflects_Nested_Private_List_And_Skips_Empty()
        {
            HashSet<string> excluded = EventDiplomacyMath.TryReadExcludedEvents(
                typeof(FakeSpecialDifficultiesValid),
                out bool permanentFailure);

            Assert.False(permanentFailure);
            Assert.NotNull(excluded);
            Assert.Equal(2, excluded.Count);
            Assert.True(EventDiplomacyMath.IsPenaltyExcluded("PROG_AN2", excluded));
            Assert.True(EventDiplomacyMath.IsPenaltyExcluded("PROG_PU2_CHOICE3EVENT", excluded));
            Assert.False(EventDiplomacyMath.IsPenaltyExcluded("OTHER", excluded));
        }

        [Fact]
        public void TryReadExcludedEvents_Absent_Type_Or_Field_Fails_Open_And_Marks_PermanentFailure()
        {
            Assert.Null(EventDiplomacyMath.TryReadExcludedEvents(null, out bool nullFailure));
            Assert.True(nullFailure);

            Assert.Null(EventDiplomacyMath.TryReadExcludedEvents(typeof(FakeSpecialDifficultiesMissingField), out bool fieldFailure));
            Assert.True(fieldFailure);
            Assert.False(EventDiplomacyMath.IsPenaltyExcluded("PROG_AN2", null));
        }

        [Fact]
        public void TryReadExcludedEvents_Present_Field_With_Null_Value_Is_Not_PermanentFailure()
        {
            HashSet<string> excluded = EventDiplomacyMath.TryReadExcludedEvents(
                typeof(FakeSpecialDifficultiesNullValue),
                out bool permanentFailure);

            Assert.False(permanentFailure);
            Assert.Null(excluded);
        }

        [Fact]
        public void TryReadExcludedEvents_Wrapped_TypeInitializationException_Marks_PermanentFailure()
        {
            bool permanentFailure = false;
            TargetInvocationException ex = Assert.Throws<TargetInvocationException>(() =>
                EventDiplomacyMath.TryReadExcludedEvents(
                    typeof(FakeSpecialDifficultiesThrowingCtor),
                    out permanentFailure));
            Assert.IsType<TypeInitializationException>(ex.InnerException);
            Assert.True(permanentFailure);
        }

        [Fact]
        public void TryReadExcludedEvents_Direct_TypeInitializationException_Marks_PermanentFailure()
        {
            bool permanentFailure = false;
            Assert.Throws<TypeInitializationException>(() =>
                EventDiplomacyMath.TryReadExcludedEvents(
                    typeof(FakeSpecialDifficultiesDirectTypeInit),
                    out permanentFailure));
            Assert.True(permanentFailure);
        }

        [Fact]
        public void TryReadExcludedEvents_Recoverable_Exception_Leaves_PermanentFailure_False()
        {
            bool permanentFailure = true;
            Assert.Throws<InvalidOperationException>(() =>
                EventDiplomacyMath.TryReadExcludedEvents(
                    typeof(FakeSpecialDifficultiesRecoverableFailure),
                    out permanentFailure));
            Assert.False(permanentFailure);
        }

        [Fact]
        public void IsPermanentTypeInitFailure_Matches_Direct_And_Wrapped_TypeInit_Only()
        {
            var typeInit = new TypeInitializationException("FakeType", new Exception("boom"));
            Assert.True(EventDiplomacyMath.IsPermanentTypeInitFailure(typeInit));
            Assert.True(EventDiplomacyMath.IsPermanentTypeInitFailure(new TargetInvocationException(typeInit)));
            Assert.False(EventDiplomacyMath.IsPermanentTypeInitFailure(new InvalidOperationException("transient")));
            Assert.False(EventDiplomacyMath.IsPermanentTypeInitFailure(new TargetInvocationException(new InvalidOperationException("transient"))));
            Assert.False(EventDiplomacyMath.IsPermanentTypeInitFailure(null));
        }

        [Fact]
        public void IsDynamicDiplomacyPenaltyEvent_Flags_Tftv_Prog_Events_And_Excludes_PU2_FollowUps()
        {
            Assert.True(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent("PROG_AN6_2"));
            Assert.True(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent("PROG_AN4"));
            Assert.True(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent("PROG_NJ3"));
            Assert.True(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent("PROG_SY4_P"));
            Assert.True(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent("PROG_SY4_T"));

            Assert.False(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent("PROG_PU2_CHOICE2EVENT"));
            Assert.False(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent("PROG_PU2_CHOICE3EVENT"));
            Assert.False(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent("EX10"));
            Assert.False(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent(string.Empty));
            Assert.False(EventDiplomacyMath.IsDynamicDiplomacyPenaltyEvent(null));
        }

        [Fact]
        public void ScaleResource_Applies_Sequential_Multipliers_And_VO31_To_Positive_Rewards_Only()
        {
            // Base 0.8 (TFTV default, setting = 1.0), no VO#31.
            Assert.Equal(500, EventDiplomacyMath.ScaleResource(625f, 0.8f));
            Assert.Equal(80, EventDiplomacyMath.ScaleResource(100f, 0.8f));
            Assert.Equal(-80, EventDiplomacyMath.ScaleResource(-100f, 0.8f));

            // VO#31 active (1.5x) at Mist exploration site: boosts positive rewards, leaves negative costs alone.
            Assert.Equal(750, EventDiplomacyMath.ScaleResource(625f, 0.8f, 1f, 1.5f));
            Assert.Equal(120, EventDiplomacyMath.ScaleResource(100f, 0.8f, 1f, 1.5f));
            Assert.Equal(-80, EventDiplomacyMath.ScaleResource(-100f, 0.8f, 1f, 1.5f));

            // Base 0.8, ResourceMultiplierSetting 1.25, plus VO#31 1.5x -> 150.
            Assert.Equal(150, EventDiplomacyMath.ScaleResource(100f, 0.8f, 1.25f, 1.5f));

            // Regression EX10: sequential float32 165 * 0.8f = 132f, * 0.75f = 99f, * 1.5f = 148.5f -> 148 (round-to-even).
            // Pre-multiplying 0.8f * 0.75f yields 99.00001f * 1.5f = 148.50002f -> 149 (wrong).
            Assert.Equal(148, EventDiplomacyMath.ScaleResource(165f, 0.8f, 0.75f, 1.5f));
            Assert.Equal(-99, EventDiplomacyMath.ScaleResource(-165f, 0.8f, 0.75f, 1.5f));

            // TFTV absent (1.0 base, 1.0 setting, 1.0 bonus).
            Assert.Equal(625, EventDiplomacyMath.ScaleResource(625f, 1f, 1f, 1f));
        }
    }
}
