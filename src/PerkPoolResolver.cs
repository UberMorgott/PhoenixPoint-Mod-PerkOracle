using System;
using System.Collections.Generic;

namespace Morgott.Oracle
{
    /// <summary>
    /// Pure ordering/dedup/filter core for the perk wiki pool. Has no Unity, TFTV or Harmony
    /// dependency: callers inject the raw candidate names, an exclusion predicate and a name->def
    /// resolver, so the selection logic is unit-testable with fakes. The TFTV/vanilla wiring lives
    /// in <see cref="TftvConfigBridge"/>; this class only orders and resolves what it is handed.
    /// </summary>
    public static class PerkPoolResolver
    {
        /// <summary>
        /// Resolve a candidate name list into an ordered, de-duplicated list of defs, dropping
        /// class-excluded names and names that do not resolve. Order follows <paramref name="rawNames"/>.
        /// </summary>
        /// <typeparam name="T">Def type (a real TacticalAbilityDef in game; a fake in tests).</typeparam>
        /// <param name="rawNames">Candidate upper-case display names for the slot; null => empty result.</param>
        /// <param name="className">Soldier class name (e.g. "Assault"); null disables the exclusion filter.</param>
        /// <param name="isExcluded">(name, className) -> true if the name is blacklisted for that class.</param>
        /// <param name="resolve">name -> def, or default(T)/null when the name has no def.</param>
        public static List<T> OrderAndResolve<T>(
            IReadOnlyList<string> rawNames,
            string className,
            Func<string, string, bool> isExcluded,
            Func<string, T> resolve)
        {
            var result = new List<T>();
            if (rawNames == null || resolve == null)
            {
                return result;
            }

            var seenNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (string name in rawNames)
            {
                if (string.IsNullOrEmpty(name) || !seenNames.Add(name))
                {
                    continue;
                }
                if (className != null && isExcluded != null && isExcluded(name, className))
                {
                    continue;
                }

                T def = resolve(name);
                // Reference types: skip nulls. Value types never null, kept as-is.
                if (def == null)
                {
                    continue;
                }
                result.Add(def);
            }

            return result;
        }

        /// <summary>
        /// Flatten all personal perk names across <paramref name="perkKeys"/> (both random lists and
        /// fixed faction/class tables) in deterministic order and resolve them into a de-duplicated def
        /// list, skipping any def rejected by <paramref name="isExcludedDef"/> (e.g. TFTV drills).
        /// </summary>
        public static List<T> FlattenAndResolveAll<T>(
            IReadOnlyList<string> perkKeys,
            IReadOnlyDictionary<string, List<string>> randomNamesByKey,
            IReadOnlyDictionary<string, Dictionary<string, Dictionary<string, string>>> fixedNamesByKey,
            Func<string, T> resolve,
            Func<T, bool> isExcludedDef = null)
        {
            var result = new List<T>();
            if (perkKeys == null || resolve == null)
            {
                return result;
            }

            var rawNames = new List<string>();
            for (int i = 0; i < perkKeys.Count; i++)
            {
                string key = perkKeys[i];
                if (string.IsNullOrEmpty(key))
                {
                    continue;
                }
                if (randomNamesByKey != null && randomNamesByKey.TryGetValue(key, out List<string> rng) && rng != null)
                {
                    rawNames.AddRange(rng);
                }
                if (fixedNamesByKey != null
                    && fixedNamesByKey.TryGetValue(key, out Dictionary<string, Dictionary<string, string>> byFaction)
                    && byFaction != null)
                {
                    var factions = new List<string>(byFaction.Keys);
                    factions.Sort(StringComparer.Ordinal);
                    for (int f = 0; f < factions.Count; f++)
                    {
                        Dictionary<string, string> byClass = byFaction[factions[f]];
                        if (byClass == null)
                        {
                            continue;
                        }
                        var classes = new List<string>(byClass.Keys);
                        classes.Sort(StringComparer.Ordinal);
                        for (int c = 0; c < classes.Count; c++)
                        {
                            rawNames.Add(byClass[classes[c]]);
                        }
                    }
                }
            }

            List<T> resolved = OrderAndResolve(rawNames, className: null, isExcluded: null, resolve: resolve);
            var seenDefs = new HashSet<T>();
            for (int i = 0; i < resolved.Count; i++)
            {
                T def = resolved[i];
                if (isExcludedDef != null && isExcludedDef(def))
                {
                    continue;
                }
                if (seenDefs.Add(def))
                {
                    result.Add(def);
                }
            }
            return result;
        }
    }
}
