using System;
using System.Collections.Generic;

namespace Morgott.Oracle
{
    /// <summary>
    /// Pure, engine-free math for TFTV's event-diplomacy scaling
    /// (<c>TFTV_GeoEventChoiceOutcome_GenerateFactionReward_SpecialDifficultiesAndVO2AndVO8_patch.Prefix</c>).
    /// Linked into Oracle.Tests so the sequential transforms and penalty-exclusion gate unit-test under net8
    /// without Unity/TFTV assemblies.
    /// </summary>
    public static class EventDiplomacyMath
    {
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
