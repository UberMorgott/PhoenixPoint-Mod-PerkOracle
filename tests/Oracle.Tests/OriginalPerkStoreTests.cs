using System.Collections.Generic;
using Morgott.Oracle;
using Xunit;

namespace Morgott.Oracle.Tests
{
    /// <summary>
    /// Unit tests for the pure swap-history core: key building, first-write-wins on the original,
    /// clear-on-revert, the "current" staleness guard, and the snapshot/restore pair the savegame
    /// round-trips through. Def names are plain strings, so nothing Unity/TFTV is involved.
    /// </summary>
    public class OriginalPerkStoreTests
    {
        private const string Key = "42#3#Personal";

        private static Dictionary<string, string> NewMap() => new Dictionary<string, string>();

        [Fact]
        public void BuildKey_CombinesCharacterTrackAndSlot()
        {
            Assert.Equal("42#3#Personal", OriginalPerkStore.BuildKey(42, 3, "Personal"));
            Assert.NotEqual(OriginalPerkStore.BuildKey(4, 23, "Personal"),
                OriginalPerkStore.BuildKey(42, 3, "Personal"));
        }

        [Fact]
        public void BuildKey_SameLevelInDifferentTracks_DoesNotCollide()
        {
            Assert.NotEqual(OriginalPerkStore.BuildKey(42, 3, "Personal"),
                OriginalPerkStore.BuildKey(42, 3, "PrimaryClass"));

            // ...and the two entries stay independent in one map.
            var map = NewMap();
            OriginalPerkStore.Record(map, OriginalPerkStore.BuildKey(42, 3, "Personal"), "Alpha", "Beta");
            OriginalPerkStore.Record(map, OriginalPerkStore.BuildKey(42, 3, "PrimaryClass"), "Gamma", "Delta");
            Assert.Equal("Alpha",
                OriginalPerkStore.GetOriginal(map, OriginalPerkStore.BuildKey(42, 3, "Personal"), "Beta"));
            Assert.Equal("Gamma",
                OriginalPerkStore.GetOriginal(map, OriginalPerkStore.BuildKey(42, 3, "PrimaryClass"), "Delta"));
        }

        [Fact]
        public void BuildKey_UnresolvableTrack_StillProducesAKey()
        {
            Assert.Equal("42#3#", OriginalPerkStore.BuildKey(42, 3, null));
        }

        // ---- baseline-on-observe (a slot changed by TFTV's own UI must stay revertable) -------------

        [Fact]
        public void Observe_FirstSighting_RecordsTheBaseline_ButOffersNothingYet()
        {
            var map = NewMap();
            Assert.True(OriginalPerkStore.Observe(map, Key, "Alpha"));
            Assert.Null(OriginalPerkStore.GetOriginal(map, Key, "Alpha"));
        }

        [Fact]
        public void Observe_SlotChangedByAnotherMod_IsStillRevertable()
        {
            // Baseline seen by the wiki, then TFTV's DrillSwapUI writes a drill into the slot behind us.
            var map = NewMap();
            OriginalPerkStore.Observe(map, Key, "Alpha");
            Assert.True(OriginalPerkStore.Observe(map, Key, "TftvDrill"));
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginal(map, Key, "TftvDrill"));
        }

        [Fact]
        public void Observe_IsIdempotent_AndKeepsTheTrueBaselineAcrossChanges()
        {
            var map = NewMap();
            OriginalPerkStore.Observe(map, Key, "Alpha");
            OriginalPerkStore.Observe(map, Key, "Beta");
            Assert.False(OriginalPerkStore.Observe(map, Key, "Beta")); // nothing new to write
            OriginalPerkStore.Observe(map, Key, "Gamma");
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginal(map, Key, "Gamma"));
        }

        [Fact]
        public void Observe_BackAtTheBaseline_ForgetsTheSlot()
        {
            var map = NewMap();
            OriginalPerkStore.Observe(map, Key, "Alpha");
            OriginalPerkStore.Observe(map, Key, "Beta");
            Assert.True(OriginalPerkStore.Observe(map, Key, "Alpha"));
            Assert.Empty(map);
        }

        [Fact]
        public void Observe_RepeatedOnAnUnchangedSlot_KeepsTheBaseline()
        {
            // Looking at the same untouched slot twice must not be read as "restored to default":
            // dropping the entry here would let a LATER change (e.g. TFTV) become the new "original".
            var map = NewMap();
            OriginalPerkStore.Observe(map, Key, "Alpha");
            Assert.False(OriginalPerkStore.Observe(map, Key, "Alpha"));
            Assert.True(OriginalPerkStore.HasBaseline(map, Key));

            OriginalPerkStore.Observe(map, Key, "TftvDrill");
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginal(map, Key, "TftvDrill"));
        }

        [Fact]
        public void Observe_ClearsOnlyAfterARealTransition()
        {
            var map = NewMap();
            OriginalPerkStore.Record(map, Key, "Alpha", "Beta");   // a swap actually happened
            Assert.True(OriginalPerkStore.Observe(map, Key, "Alpha")); // ...and was undone
            Assert.Empty(map);
        }

        [Fact]
        public void Observe_DoesNotOverwriteASwapRecordedBaseline()
        {
            var map = NewMap();
            OriginalPerkStore.Record(map, Key, "Alpha", "Beta");
            OriginalPerkStore.Observe(map, Key, "Beta");
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginal(map, Key, "Beta"));
        }

        [Fact]
        public void Observe_NullArguments_AreNoOps()
        {
            Assert.False(OriginalPerkStore.Observe(null, Key, "Alpha"));
            Assert.False(OriginalPerkStore.Observe(NewMap(), null, "Alpha"));
            Assert.False(OriginalPerkStore.Observe(NewMap(), Key, null));
        }

        [Fact]
        public void FirstSwap_RecordsOriginal_AndIsOffered()
        {
            var map = NewMap();
            OriginalPerkStore.Record(map, Key, "Alpha", "Beta");
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginal(map, Key, "Beta"));
        }

        [Fact]
        public void SecondSwap_KeepsTrueOriginal_NotTheIntermediate()
        {
            var map = NewMap();
            OriginalPerkStore.Record(map, Key, "Alpha", "Beta");
            OriginalPerkStore.Record(map, Key, "Beta", "Gamma");
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginal(map, Key, "Gamma"));
        }

        [Fact]
        public void SwapBackToOriginal_ClearsTheEntry()
        {
            var map = NewMap();
            OriginalPerkStore.Record(map, Key, "Alpha", "Beta");
            OriginalPerkStore.Record(map, Key, "Beta", "Gamma");
            Assert.True(OriginalPerkStore.Record(map, Key, "Gamma", "Alpha"));
            Assert.Empty(map);
            Assert.Null(OriginalPerkStore.GetOriginal(map, Key, "Alpha"));
        }

        [Fact]
        public void StaleCurrent_OffersNothing()
        {
            // Another campaign's soldier reusing the same GeoCharacter.Id, or the slot rewritten by
            // someone else: the recorded "current" no longer matches, so no revert is offered.
            var map = NewMap();
            OriginalPerkStore.Record(map, Key, "Alpha", "Beta");
            Assert.Null(OriginalPerkStore.GetOriginal(map, Key, "SomethingElse"));
        }

        [Fact]
        public void UnknownSlot_OffersNothing()
        {
            Assert.Null(OriginalPerkStore.GetOriginal(NewMap(), Key, "Beta"));
        }

        [Fact]
        public void NullArguments_AreNoOps()
        {
            Assert.False(OriginalPerkStore.Record(null, Key, "Alpha", "Beta"));
            Assert.False(OriginalPerkStore.Record(NewMap(), null, "Alpha", "Beta"));
            Assert.False(OriginalPerkStore.Record(NewMap(), Key, null, "Beta"));
            Assert.Null(OriginalPerkStore.GetOriginal(null, Key, "Beta"));
            Assert.Null(OriginalPerkStore.GetOriginal(NewMap(), Key, null));
        }

        // ---- savegame round trip (what OracleGeoscapeMod hands to the game and gets back) -----------

        [Fact]
        public void SnapshotThenLoadFrom_RoundTripsTheLiveHistory()
        {
            OriginalPerkStore.Clear();
            OriginalPerkStore.RecordSwap(42, 3, "Personal", "Alpha", "Beta");
            Dictionary<string, string> saved = OriginalPerkStore.Snapshot();

            OriginalPerkStore.Clear(); // geoscape start: a new campaign inherits nothing
            Assert.False(OriginalPerkStore.HasBaseline(42, 3, "Personal"));

            OriginalPerkStore.LoadFrom(saved);
            Assert.True(OriginalPerkStore.HasBaseline(42, 3, "Personal"));
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginalDefName(42, 3, "Personal", "Beta"));
        }

        [Fact]
        public void Snapshot_IsACopy_SoLaterSwapsDoNotMutateIt()
        {
            OriginalPerkStore.Clear();
            OriginalPerkStore.RecordSwap(42, 3, "Personal", "Alpha", "Beta");
            Dictionary<string, string> saved = OriginalPerkStore.Snapshot();

            OriginalPerkStore.RecordSwap(42, 3, "Personal", "Beta", "Alpha"); // reverted -> entry dropped
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginal(saved, Key, "Beta"));
        }

        [Fact]
        public void LoadFrom_TakesOnlyOurOwnEntries_AndToleratesNull()
        {
            OriginalPerkStore.Clear();
            OriginalPerkStore.LoadFrom(null); // must not throw
            Assert.False(OriginalPerkStore.HasBaseline(42, 3, "Personal"));

            OriginalPerkStore.LoadFrom(new Dictionary<string, string>
            {
                { "o:" + Key, "Alpha" },
                { "c:" + Key, "Beta" },
                { "unrelated", "junk" },
                { "o:9#9#Personal", "" },
            });
            Assert.Equal("Alpha", OriginalPerkStore.GetOriginalDefName(42, 3, "Personal", "Beta"));
            Assert.False(OriginalPerkStore.HasBaseline(9, 9, "Personal"));
            Assert.Equal(2, OriginalPerkStore.Snapshot().Count);
        }

        // ---- drill protection, poisoned-entry repair & Project Osiris migration (v1.7.2) ------------

        private static bool IsTestDrill(string name) =>
            name == "Drill_ShockDrop" || name == "Drill_ShieldedRiposte" || name == "Drill_SnapBraceLegacy";

        [Fact]
        public void Observe_NeverBaselinesADrill()
        {
            var map = NewMap();
            Assert.False(OriginalPerkStore.Observe(map, Key, "Drill_ShockDrop", IsTestDrill));
            Assert.Empty(map);
            Assert.False(OriginalPerkStore.HasBaseline(map, Key, IsTestDrill));
        }

        [Fact]
        public void Record_NeverBaselinesADrill_WhenNoStoredOriginal()
        {
            var map = NewMap();
            Assert.False(OriginalPerkStore.Record(map, Key, "Drill_ShockDrop", "Drill_ShieldedRiposte", IsTestDrill));
            Assert.Empty(map);
            Assert.Null(OriginalPerkStore.GetOriginal(map, Key, "Drill_ShieldedRiposte", IsTestDrill));
        }

        [Fact]
        public void Record_PreservesValidNonDrillOriginal_AcrossMultipleDrillSwaps()
        {
            var map = NewMap();
            Assert.False(OriginalPerkStore.Record(map, Key, "AmplifyPain_AbilityDef", "Drill_ShockDrop", IsTestDrill));
            Assert.False(OriginalPerkStore.Record(map, Key, "Drill_ShockDrop", "Drill_ShieldedRiposte", IsTestDrill));
            Assert.Equal("AmplifyPain_AbilityDef",
                OriginalPerkStore.GetOriginal(map, Key, "Drill_ShieldedRiposte", IsTestDrill));
        }

        [Fact]
        public void PoisonedDrillBaseline_TreatedAsMissing_AndCleanedUpOnRevertToRecoveredOriginal()
        {
            var map = new Dictionary<string, string>
            {
                { "o:" + Key, "Drill_ShockDrop" },
                { "c:" + Key, "Drill_ShockDrop" },
            };

            // Poisoned entry must report missing/invalid so fixed-slot recovery can run.
            Assert.False(OriginalPerkStore.HasBaseline(map, Key, IsTestDrill));
            Assert.Null(OriginalPerkStore.GetOriginal(map, Key, "Drill_ShockDrop", IsTestDrill));
            Assert.False(OriginalPerkStore.Observe(map, Key, "Drill_ShockDrop", IsTestDrill));

            // Reverting to recovered original cleans up both o: and c:.
            Assert.True(OriginalPerkStore.Record(map, Key, "AmplifyPain_AbilityDef", "AmplifyPain_AbilityDef", IsTestDrill));
            Assert.Empty(map);
        }

        [Fact]
        public void PoisonedDrillBaseline_ReplacedWithRecoveredOriginal_WhenReSwappedToAnotherDrill()
        {
            var map = new Dictionary<string, string>
            {
                { "o:" + Key, "Drill_SnapBraceLegacy" },
                { "c:" + Key, "Drill_SnapBraceLegacy" },
            };

            Assert.False(OriginalPerkStore.Record(map, Key, "Resurrect_AbilityDef", "Drill_ShockDrop", IsTestDrill));
            Assert.Equal("Resurrect_AbilityDef",
                OriginalPerkStore.GetOriginal(map, Key, "Drill_ShockDrop", IsTestDrill));
        }

        [Fact]
        public void PoisonedDrillBaseline_CleanedUp_WhenSwappingFromDrillWithoutRecoveredOriginal()
        {
            var map = new Dictionary<string, string>
            {
                { "o:" + Key, "Drill_ShockDrop" },
                { "c:" + Key, "Drill_ShockDrop" },
            };

            Assert.True(OriginalPerkStore.Record(map, Key, "Drill_ShockDrop", "SomeOtherPerk", IsTestDrill));
            Assert.Empty(map);
        }

        [Fact]
        public void UnknownNonDrillStoredOriginal_IsPreservedAndNeverAutoDeleted()
        {
            // A non-drill def renamed/removed by an update must NOT be mistaken for a poisoned drill.
            var map = new Dictionary<string, string>
            {
                { "o:" + Key, "OldRenamedPerk_AbilityDef" },
                { "c:" + Key, "Drill_ShockDrop" },
            };

            Assert.True(OriginalPerkStore.HasBaseline(map, Key, IsTestDrill));
            Assert.Equal("OldRenamedPerk_AbilityDef",
                OriginalPerkStore.GetOriginal(map, Key, "Drill_ShockDrop", IsTestDrill));

            // Swapping to another drill preserves the unknown non-drill original.
            Assert.False(OriginalPerkStore.Record(map, Key, "Drill_ShockDrop", "Drill_ShieldedRiposte", IsTestDrill));
            Assert.Equal("OldRenamedPerk_AbilityDef",
                OriginalPerkStore.GetOriginal(map, Key, "Drill_ShieldedRiposte", IsTestDrill));
        }

        [Fact]
        public void MigrateCharacter_CopiesOnlyMatchingSlots_AndSkipsPoisonedDrills()
        {
            var map = new Dictionary<string, string>
            {
                // Slot 6 matches new body -> must migrate.
                { "o:10#6#Personal", "AmplifyPain_AbilityDef" },
                { "c:10#6#Personal", "Drill_ShockDrop" },
                // Slot 2 does NOT match new body -> must NOT migrate.
                { "o:10#2#Personal", "Reckless_AbilityDef" },
                { "c:10#2#Personal", "CloseQuarters_AbilityDef" },
                // Slot 4 has poisoned drill original -> must NOT migrate.
                { "o:10#4#Personal", "Drill_SnapBraceLegacy" },
                { "c:10#4#Personal", "Drill_SnapBraceLegacy" },
                // Different soldier -> untouched.
                { "o:99#6#Personal", "Other_AbilityDef" },
                { "c:99#6#Personal", "OtherNew_AbilityDef" },
            };

            int migrated = OriginalPerkStore.MigrateCharacter(map, 10, 20, (level0, trackKey) =>
            {
                if (trackKey != "Personal") return null;
                if (level0 == 6) return "Drill_ShockDrop";
                if (level0 == 2) return "DifferentAbility";
                if (level0 == 4) return "Drill_SnapBraceLegacy";
                return null;
            }, IsTestDrill);

            Assert.Equal(1, migrated);
            Assert.Equal("AmplifyPain_AbilityDef",
                OriginalPerkStore.GetOriginal(map, OriginalPerkStore.BuildKey(20, 6, "Personal"), "Drill_ShockDrop", IsTestDrill));
            Assert.False(OriginalPerkStore.HasBaseline(map, OriginalPerkStore.BuildKey(20, 2, "Personal"), IsTestDrill));
            Assert.False(OriginalPerkStore.HasBaseline(map, OriginalPerkStore.BuildKey(20, 4, "Personal"), IsTestDrill));
        }

        // ---- Project Osiris persisted fixed-recovery exclusion (x:<charId>) ------------------------

        [Fact]
        public void FixedRecoveryExclusion_MarksChecksAndIgnoresInvalidIds()
        {
            var map = NewMap();
            Assert.False(OriginalPerkStore.IsFixedRecoveryExcluded(map, 20));
            Assert.False(OriginalPerkStore.MarkFixedRecoveryExcluded(null, 20));
            Assert.False(OriginalPerkStore.MarkFixedRecoveryExcluded(map, 0));
            Assert.False(OriginalPerkStore.MarkFixedRecoveryExcluded(map, -5));
            Assert.False(OriginalPerkStore.IsFixedRecoveryExcluded(null, 20));
            Assert.False(OriginalPerkStore.IsFixedRecoveryExcluded(map, 0));

            Assert.True(OriginalPerkStore.MarkFixedRecoveryExcluded(map, 20));
            Assert.False(OriginalPerkStore.MarkFixedRecoveryExcluded(map, 20)); // idempotent
            Assert.True(OriginalPerkStore.IsFixedRecoveryExcluded(map, 20));
            Assert.Equal("osiris", map["x:20"]);
            Assert.False(OriginalPerkStore.IsFixedRecoveryExcluded(map, 21));
        }

        [Fact]
        public void FixedRecoveryExclusion_RoundTripsThroughSnapshotAndLoadFrom_AndCoexistsWithSlots()
        {
            OriginalPerkStore.Clear();
            OriginalPerkStore.RecordSwap(20, 6, "Personal", "AmplifyPain_AbilityDef", "Drill_ShockDrop", IsTestDrill);
            OriginalPerkStore.MarkFixedRecoveryExcluded(20);
            OriginalPerkStore.MarkFixedRecoveryExcluded(30); // excluded even with zero swapped slots

            Dictionary<string, string> saved = OriginalPerkStore.Snapshot();
            Assert.Equal(4, saved.Count); // o:20#6#Personal, c:20#6#Personal, x:20, x:30

            OriginalPerkStore.Clear();
            Assert.False(OriginalPerkStore.IsFixedRecoveryExcluded(20));
            Assert.False(OriginalPerkStore.IsFixedRecoveryExcluded(30));

            OriginalPerkStore.LoadFrom(saved);
            Assert.True(OriginalPerkStore.IsFixedRecoveryExcluded(20));
            Assert.True(OriginalPerkStore.IsFixedRecoveryExcluded(30));
            Assert.Equal("AmplifyPain_AbilityDef",
                OriginalPerkStore.GetOriginalDefName(20, 6, "Personal", "Drill_ShockDrop", IsTestDrill));

            // Coexists with MigrateCharacter without interfering with slot migration.
            var map = OriginalPerkStore.Snapshot();
            int migrated = OriginalPerkStore.MigrateCharacter(map, 20, 40,
                (level0, trackKey) => level0 == 6 && trackKey == "Personal" ? "Drill_ShockDrop" : null,
                IsTestDrill);
            Assert.Equal(1, migrated);
            Assert.True(OriginalPerkStore.IsFixedRecoveryExcluded(map, 20));
            Assert.Equal("AmplifyPain_AbilityDef",
                OriginalPerkStore.GetOriginal(map, OriginalPerkStore.BuildKey(40, 6, "Personal"), "Drill_ShockDrop", IsTestDrill));
        }
    }
}
