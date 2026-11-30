using System;
using System.Collections.Generic;
using System.Reflection;

namespace Morgott.Oracle
{
    /// <summary>
    /// Pure, engine-free math and reflection helpers for TFTV's event-reward scaling
    /// (<c>TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch</c> and VO#31).
    /// Linked into Oracle.Tests so the sequential transforms, resource scaling, and nested-type reflection
    /// unit-test under net8 without Unity/TFTV assemblies.
    /// </summary>
    public static class EventDiplomacyMath
    {
        // Event IDs mutated in place by TFTVDiplomacyPenalties.ImplementDiplomaticPenalties in
        // GeoscapeEventSystem.OnEventTriggered Prefix when DiplomaticPenaltiesSetting is ON
        // (refs/TFTV-src TFTVDiplomacyPenalties.cs:32-38, 219-361). Several gain a second "postpone"
        // choice (e.g. PROG_AN6_2) and/or extra diplomacy penalties before HasSingleChoice is evaluated.
        private static readonly HashSet<string> DynamicDiplomacyPenaltyEvents = new HashSet<string>(StringComparer.Ordinal)
        {
            "PROG_AN2", "PROG_NJ1", "PROG_SY1",
            "PROG_AN4", "PROG_NJ2", "PROG_SY3_WIN",
            "PROG_AN6", "PROG_AN6_2", "PROG_NJ3",
            "PROG_SY4_T", "PROG_SY4_P"
        };

        /// <summary>
        /// True if <paramref name="eventId"/> is mutated dynamically by TFTV's
        /// <c>ImplementDiplomaticPenalties</c> in <c>OnEventTriggered</c> when diplomatic penalties are ON.
        /// </summary>
        public static bool IsDynamicDiplomacyPenaltyEvent(string eventId)
        {
            return !string.IsNullOrEmpty(eventId) && DynamicDiplomacyPenaltyEvents.Contains(eventId);
        }

        /// <summary>
        /// True when <paramref name="ex"/> is a CLR <see cref="TypeInitializationException"/> (either direct,
        /// as on Mono, or wrapped in <see cref="TargetInvocationException"/>). Type-initializer failures are
        /// permanent for the AppDomain lifetime, so callers should latch instead of retrying every hover.
        /// </summary>
        public static bool IsPermanentTypeInitFailure(Exception ex)
        {
            while (ex is TargetInvocationException tie && tie.InnerException != null)
            {
                ex = tie.InnerException;
            }
            return ex is TypeInitializationException;
        }

        /// <summary>
        /// Reflects TFTV's nested
        /// <c>OnGeoscape.TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch.ExcludedEventsDiplomacyPenalty</c>
        /// static field off <paramref name="specialDifficultiesType"/> and copies its non-empty ids into a set.
        /// Sets <paramref name="permanentFailure"/> to true when the type/nested type/field is absent, has an
        /// incompatible type, or reading hits a permanent <see cref="TypeInitializationException"/> (direct or
        /// wrapped in <see cref="TargetInvocationException"/>); leaves it false for recoverable failures
        /// (<c>null</c> value before init or transient exceptions) so callers can retry.
        /// </summary>
        public static HashSet<string> TryReadExcludedEvents(Type specialDifficultiesType, out bool permanentFailure)
        {
            const BindingFlags anyNested = BindingFlags.Public | BindingFlags.NonPublic;
            Type onGeoscape = specialDifficultiesType?.GetNestedType("OnGeoscape", anyNested);
            Type patch = onGeoscape?.GetNestedType(
                "TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch",
                anyNested);
            FieldInfo field = patch?.GetField(
                "ExcludedEventsDiplomacyPenalty",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (field == null || !typeof(IEnumerable<string>).IsAssignableFrom(field.FieldType))
            {
                permanentFailure = true;
                return null;
            }

            permanentFailure = false;
            try
            {
                if (!(field.GetValue(null) is IEnumerable<string> excluded))
                {
                    return null;
                }

                var set = new HashSet<string>(StringComparer.Ordinal);
                foreach (string id in excluded)
                {
                    if (!string.IsNullOrEmpty(id))
                    {
                        set.Add(id);
                    }
                }
                return set;
            }
            catch (Exception ex) when (IsPermanentTypeInitFailure(ex))
            {
                permanentFailure = true;
                throw;
            }
        }

        /// <summary>
        /// Reproduces TFTV's exact three sequential <c>float</c> multiplications on event-outcome resources:
        /// (1) unconditional base scalar (<c>0.8f</c>, <c>TFTVSpecialDifficulties.cs:434</c>),
        /// (2) unconditional campaign setting (<c>ResourceMultiplierSetting</c> when != 1, line 445),
        /// (3) positive-only Mist exploration bonus (VO#31 <c>1.5f</c>, <c>WorldOmens.cs:554</c>),
        /// rounded once via round-to-even (matching <c>Mathf.RoundToInt</c>). Keeping steps 1 and 2 separate
        /// preserves IEEE-754 float32 rounding (e.g. EX10: <c>165 * 0.8f = 132f</c>, <c>* 0.75f = 99f</c>,
        /// <c>* 1.5f = 148.5f -> 148</c>, whereas pre-multiplying <c>0.8f * 0.75f</c> rounds to 149).
        /// </summary>
        public static int ScaleResource(
            float rawValue,
            float baseEventMultiplier,
            float resourceSettingMultiplier = 1f,
            float mistExplorationBonus = 1f)
        {
            float value = rawValue;
            if (baseEventMultiplier != 1f)
            {
                value *= baseEventMultiplier;
            }
            if (resourceSettingMultiplier != 1f)
            {
                value *= resourceSettingMultiplier;
            }
            if (mistExplorationBonus != 1f && value > 0f)
            {
                value *= mistExplorationBonus;
            }
            return (int)Math.Round((double)value);
        }

        /// <summary>
        /// True if <paramref name="eventId"/> is in TFTV's <c>ExcludedEventsDiplomacyPenalty</c> set.
        /// Fails open (returns false) when the event id is missing or the exclusion set was not resolved.
        /// </summary>
        public static bool IsPenaltyExcluded(string eventId, ISet<string> excludedEvents)
        {
            return !string.IsNullOrEmpty(eventId)
                   && excludedEvents != null
                   && excludedEvents.Contains(eventId);
        }

        /// <summary>
        /// Reproduces TFTV's sequential in-place mutations on <c>OutcomeDiplomacyChange.Value</c>
        /// in the exact same order and with the same rounding as Unity's <c>Mathf.CeilToInt</c> and
        /// <c>Mathf.RoundToInt</c>.
        /// </summary>
        public static int Compute(
            int raw,
            bool isPhoenix,
            bool diplomaticPenalties,
            bool penaltyExcluded,
            bool rookieDifficulty,
            bool voidOmen2,
            bool voidOmen8)
        {
            if (raw == 0)
            {
                return 0;
            }

            int v = raw;

            // 1. Diplomatic-penalties option: non-excluded Phoenix penalty doubles.
            if (diplomaticPenalties && !penaltyExcluded && isPhoenix && v <= 0)
            {
                v *= 2;
            }

            // 2. Rookie/Easy geoscape (difficulty Order == 1): Phoenix reward doubles.
            if (rookieDifficulty && isPhoenix && v >= 0)
            {
                v *= 2;
            }

            // 3. Void Omen #2: any non-zero value halved (ceil — matches Mathf.CeilToInt(v * 0.5f)).
            if (voidOmen2 && v != 0)
            {
                v = (int)Math.Ceiling((double)(v * 0.5f));
            }

            // 4. Void Omen #8: non-Phoenix penalty scaled by 1.5 (round-to-even — matches Mathf.RoundToInt(v * 1.5f)).
            if (voidOmen8 && v <= 0 && !isPhoenix)
            {
                v = (int)Math.Round((double)(v * 1.5f));
            }

            return v;
        }
    }
}
