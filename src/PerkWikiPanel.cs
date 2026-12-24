using System;
using System.Collections.Generic;
using System.Linq;
using Base.Core;
using PhoenixPoint.Common.Entities;
using PhoenixPoint.Common.Entities.Characters;
using PhoenixPoint.Common.Entities.GameTagsTypes;
using PhoenixPoint.Geoscape.Entities;
using PhoenixPoint.Geoscape.Levels;
using PhoenixPoint.Geoscape.Levels.Factions;
using PhoenixPoint.Geoscape.View.ViewControllers;
using PhoenixPoint.Geoscape.View.ViewControllers.Progression;
using PhoenixPoint.Geoscape.View.ViewControllers.Roster;
using PhoenixPoint.Tactical.Entities.Abilities;
using UnityEngine;
using UnityEngine.UI;

namespace Morgott.Oracle
{
    /// <summary>
    /// A self-contained UGUI overlay listing candidate perk icons in a scrollable grid. Owns a single
    /// live instance: Open builds+shows it on top of the screen's canvas; Close destroys it. Clicking
    /// the transparent backdrop (outside the panel) also closes it. Depends on nothing in TFTV.
    /// </summary>
    public static class PerkWikiPanel
    {
        private const int Columns = 6;
        private const float CellSize = 110f;
        private const float CellSpacing = 8f;
        private const float Padding = 16f;
        private const float MaxPanelHeight = 620f;
        private const float TitleHeight = 44f;

        // I2 term for the wiki title; the literal is the English fallback when the term is missing.
        private const string TitleTerm = "ORACLE_WIKI_TITLE";
        private const string TitleFallback = "POSSIBLE SKILLS";

        // Section headers for the two-section class wiki (I2 terms + English fallbacks).
        private const string SectionClassTerm = "ORACLE_WIKI_SECTION_CLASS";
        private const string SectionClassFallback = "CLASS ABILITIES";
        private const string SectionRandomTerm = "ORACLE_WIKI_SECTION_RANDOM";
        private const string SectionRandomFallback = "RANDOM PERKS";

        // Drills row (TFTV only — nothing below is ever reached without TFTV; see BuildDrillsRow).
        private const string SectionDrillsTerm = "ORACLE_WIKI_SECTION_DRILLS";
        private const string SectionDrillsFallback = "DRILLS";
        private const string DrillAnyClassTerm = "ORACLE_DRILL_ANY_CLASS";
        private const string DrillAnyClassFallback = "Any class";
        private const string DrillRequirementsTerm = "ORACLE_DRILL_REQUIREMENTS";
        private const string DrillRequirementsFallback = "Requirements";
        private const string DrillNoRequirementsTerm = "ORACLE_DRILL_NO_REQUIREMENTS";
        private const string DrillNoRequirementsFallback = "No requirements";
        private const string DrillAvailableTerm = "ORACLE_DRILL_STATUS_AVAILABLE";
        private const string DrillAvailableFallback = "Available";
        private const string DrillTakenTerm = "ORACLE_DRILL_STATUS_TAKEN";
        private const string DrillTakenFallback = "Already learned";
        private const string DrillLockedTerm = "ORACLE_DRILL_STATUS_LOCKED";
        private const string DrillLockedFallback = "Locked";
        private const string DrillLevelTerm = "ORACLE_DRILL_LEVEL";
        private const string DrillLevelFallback = "Level";
        private const string DrillOrTerm = "ORACLE_DRILL_OR";
        private const string DrillOrFallback = "or";
        private const string DrillResearchTerm = "ORACLE_DRILL_RESEARCH";
        private const string DrillResearchFallback = "Research";
        private const string DrillTrainingFacilityTerm = "ORACLE_DRILL_TRAINING_FACILITY";
        private const string DrillTrainingFacilityFallback = "Requires a functioning Training Facility";
        private const float DrillInfoWidth = 520f; // wrap width of the drill requirement flyout text

        // Fraction of the root canvas a wiki panel may cover (the rest is the visible backdrop margin).
        private const float ScreenFill = 0.92f;

        // Class-wiki (3-row native-cell tab panel) layout.
        private const int MaxRowColumns = 10;   // preferred wrap width; narrowed to what the screen holds
        private const float RowSpacing = 12f;    // vertical gap between the tabs row / title / sections
        private const float RowLabelHeight = 26f;

        private static GameObject _root;
        private static Font _titleFont;

        // Width (root-canvas units) a class-wiki row may use, measured once when that panel is built and
        // read by BuildRowGrid. 0 = not measured -> rows keep the preferred MaxRowColumns wrap.
        private static float _rowAvailableWidth;

        // Single native ability-tooltip clone, owned by the panel: created in Open, destroyed in Close.
        // Shared by every icon's WikiAbilityTooltipTrigger so there's exactly one live tooltip.
        private static GameObject _tooltipGo;
        // Full-screen sorting wrapper that parents the tooltip clone; its overrideSorting Canvas keeps the
        // tooltip topmost regardless of sibling order (destroying it also destroys the clone child).
        private static GameObject _tooltipLayer;
        private static GeoRosterAbilityDetailTooltip _tooltip;

        // CanvasGroup used to blank the whole wiki while a native modal owns the screen (see
        // SetModalBlocked). Added lazily, dropped with the panel in Close.
        private static CanvasGroup _rootGroup;

        public static bool IsOpen => (UnityEngine.Object)(object)_root != (UnityEngine.Object)null;

        /// <summary>
        /// True only when the currently-open panel is the dual-class subclass picker's "CLASS PERKS"
        /// preview banner. Used by <see cref="UIStateGeoModalOnCancelPatch"/> /
        /// <see cref="UIStateGeoModalExitStatePatch"/> so they never interfere with other modals.
        /// </summary>
        internal static bool OpenedFromSubclassPicker { get; private set; }

        /// <summary>Live swap context for the open swap wiki, or null for read-only / closed panels.</summary>
        internal static PerkSwapContext ActiveSwapContext { get; private set; }

        /// <summary>
        /// Hide/restore the whole wiki while a native modal (our swap confirmation) is up.
        ///
        /// The modal cannot be lifted above us: OpenModal's <c>forceOnTop</c> only pushes a VIEW STATE
        /// (GeoscapeView.cs:871-874), and the popup is a shared vanilla object on the same canvas we
        /// deliberately attach to as last sibling — so the only native-safe move is to stand down.
        /// A confirmation is modal anyway: the surface behind it must be neither visible nor clickable.
        ///
        /// Uses a CanvasGroup, NOT SetActive/rebuild, so nothing in the panel is torn down: scroll
        /// position, selected class tab and any open flyout are exactly as they were when the player
        /// cancels. No-op when no wiki is open. Never throws.
        /// </summary>
        internal static void SetModalBlocked(bool blocked)
        {
            try
            {
                if ((UnityEngine.Object)(object)_root == (UnityEngine.Object)null)
                {
                    return;
                }
                if ((UnityEngine.Object)(object)_rootGroup == (UnityEngine.Object)null)
                {
                    _rootGroup = _root.GetComponent<CanvasGroup>() ?? _root.AddComponent<CanvasGroup>();
                }
                _rootGroup.alpha = blocked ? 0f : 1f;
                _rootGroup.interactable = !blocked;
                _rootGroup.blocksRaycasts = !blocked;
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.SetModalBlocked failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Build and show the wiki for <paramref name="defs"/> parented to <paramref name="canvas"/>.
        /// Rebuilds from scratch (idempotent): any prior instance is closed first. No-op if inputs are
        /// null/empty. Swallows and logs all errors so it can never break the host screen.
        /// </summary>
        public static void Open(Canvas canvas, List<TacticalAbilityDef> defs, PerkSwapContext swapContext = null,
            string titleTerm = TitleTerm, string titleFallback = TitleFallback)
        {
            try
            {
                Close();
                if (!OracleMain.EnablePerkWiki)
                {
                    return; // feature disabled -> no panel; every open path routes through here
                }
                if ((UnityEngine.Object)(object)canvas == (UnityEngine.Object)null || defs == null || defs.Count == 0)
                {
                    return;
                }

                // The PANEL rides the OUTERMOST canvas (same one UITooltipText/TTUtil.GetRootCanvas
                // parents tooltips to) and deliberately gets NO Canvas/overrideSorting/GraphicRaycaster
                // of its OWN: that would (1) render the native ability tooltip behind us and (2) add a
                // fresh raycaster that delays pointer-enter under a stationary cursor. The root canvas
                // already has a GraphicRaycaster covering our descendants, so the backdrop still clicks.
                Canvas rootCanvas = canvas.rootCanvas;
                Transform rootParent = ((UnityEngine.Object)(object)rootCanvas != (UnityEngine.Object)null)
                    ? rootCanvas.transform
                    : canvas.transform;

                // Clone ONE native ability tooltip, shared by all icon triggers (destroyed in Close;
                // non-fatal if the template is absent). It lives under a full-screen sorting WRAPPER with
                // overrideSorting (the wrapper carries the Canvas, NEVER the tooltip root — a Canvas there
                // breaks the native ContentSizeFitter word-wrap), mirroring TFTV's recruit overlay
                // (overrideSorting on an ANCESTOR canvas, never on the tooltip). Its sortingOrder is a hard
                // constant that sits above EVERY UI surface (see WikiIconFactory.TooltipSortingOrder — a
                // single ancestor-canvas order is unreliable); same constant as SubclassConfirmPopupDecorator
                // => identical z-behavior on both surfaces.
                CreateTooltipClone(rootParent, WikiIconFactory.TooltipSortingOrder);

                _root = new GameObject("RolledPerkWiki", typeof(RectTransform));
                _root.transform.SetParent(rootParent, false);
                StretchFull(_root.GetComponent<RectTransform>());
                // Keep the panel above sibling content of the root canvas (plain last-sibling). The
                // tooltip's own overrideSorting wrapper (created above) keeps it above THIS panel in turn.
                _root.transform.SetAsLastSibling();

                // Backdrop: full-screen transparent button; clicking it (outside the panel) closes.
                var backdropGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
                backdropGo.transform.SetParent(_root.transform, false);
                StretchFull(backdropGo.GetComponent<RectTransform>());
                var backdropImg = backdropGo.GetComponent<Image>();
                ((Graphic)backdropImg).color = new Color(0f, 0f, 0f, 0.35f);
                backdropImg.raycastTarget = true;
                backdropGo.GetComponent<Button>().onClick.AddListener(Close);

                BuildPanel(_root.transform, defs, rootCanvas, swapContext, titleTerm, titleFallback);
                ActiveSwapContext = swapContext;
                OpenedFromSubclassPicker = swapContext == null
                    && string.Equals(titleTerm, SubclassWikiClickHandler.ClassTitleTerm, StringComparison.Ordinal);
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.Open failed: " + ex.Message);
                Close();
            }
        }

        /// <summary>
        /// Build and show the READ-ONLY class wiki for <paramref name="character"/>: a CENTERED panel of
        /// THREE rows of native ability cells — (row 1) every playable class as a clickable TAB (the
        /// soldier's own main/secondary classes lit bright, the rest greyed), (row 2) the selected class's
        /// main ability track, (row 3) its additional/random personal-perk pool (TFTV-aware). Every cell is
        /// a verbatim clone of the game's own <see cref="AbilityTrackSkillEntryElement"/>. Reuses the
        /// single-instance machinery of <see cref="Open"/> (shared tooltip clone, backdrop, <see cref="Close"/>).
        /// Clicking a tab switches rows 2-3 in place (no reopen). View-only (no swap). Self-heals on any error.
        /// </summary>
        public static void OpenClassWiki(Canvas canvas, GeoCharacter character)
        {
            try
            {
                Close();
                if (!OracleMain.EnablePerkWiki)
                {
                    return; // feature disabled -> no panel
                }
                if ((UnityEngine.Object)(object)canvas == (UnityEngine.Object)null
                    || character == null || character.Progression == null)
                {
                    return;
                }
                SpecializationDef mainSpec = character.Progression.MainSpecDef;
                if ((UnityEngine.Object)(object)mainSpec == (UnityEngine.Object)null)
                {
                    return;
                }

                LogNativeTrackComparison(character, mainSpec);

                Canvas rootCanvas = canvas.rootCanvas;
                Transform rootParent = ((UnityEngine.Object)(object)rootCanvas != (UnityEngine.Object)null)
                    ? rootCanvas.transform
                    : canvas.transform;

                // Shared native ability tooltip (same overrideSorting wrapper as the swap wiki).
                CreateTooltipClone(rootParent, WikiIconFactory.TooltipSortingOrder);

                _root = new GameObject("ClassWiki", typeof(RectTransform));
                _root.transform.SetParent(rootParent, false);
                StretchFull(_root.GetComponent<RectTransform>());
                _root.transform.SetAsLastSibling();

                // Backdrop: full-screen transparent button; clicking outside the panel closes the wiki.
                var backdropGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
                backdropGo.transform.SetParent(_root.transform, false);
                StretchFull(backdropGo.GetComponent<RectTransform>());
                var backdropImg = backdropGo.GetComponent<Image>();
                ((Graphic)backdropImg).color = new Color(0f, 0f, 0f, 0.35f);
                backdropImg.raycastTarget = true;
                backdropGo.GetComponent<Button>().onClick.AddListener(Close);

                BuildClassTabWiki(_root.transform, character, mainSpec, rootCanvas);
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.OpenClassWiki failed: " + ex.Message);
                Close();
            }
        }

        /// <summary>
        /// The centered three-row native-cell panel. Row 1 = class tabs (owned classes bright, others grey,
        /// all clickable); rows 2-3 = the selected class's main track + random pool, rebuilt in place on a tab
        /// switch. The panel auto-sizes to its content (VerticalLayoutGroup + ContentSizeFitter) so each
        /// class's differing row lengths center cleanly. Needs a live native cell to clone; no-op if none is
        /// reachable (the progression screen isn't open). Fully guarded.
        /// </summary>
        private static void BuildClassTabWiki(Transform parent, GeoCharacter character, SpecializationDef mainSpec,
            Canvas rootCanvas)
        {
            AbilityTrackSkillEntryElement template = FindTemplateCell();
            if ((UnityEngine.Object)(object)template == (UnityEngine.Object)null)
            {
                return; // no native cell to clone -> nothing to show
            }
            float cellSize = MeasureCellSize(template);

            // Row wrap budget for this panel (see BuildRowGrid); height is handled by FitToScreen below.
            MeasureAvailableArea(rootCanvas, out _rowAvailableWidth, out float _);

            // Owned classes (main + secondary) render bright; the rest greyed. Reference identity.
            var owned = new HashSet<SpecializationDef>();
            foreach (SpecializationDef s in character.Progression.GetSpecializations())
            {
                if ((UnityEngine.Object)(object)s != (UnityEngine.Object)null)
                {
                    owned.Add(s);
                }
            }

            // All playable classes as tabs; make sure the soldier's own classes are present even if the
            // universe omitted them.
            List<SpecializationDef> classes = ClassPerkProvider.GetPlayableClasses();
            foreach (SpecializationDef s in owned)
            {
                if ((UnityEngine.Object)(object)s != (UnityEngine.Object)null && !classes.Contains(s))
                {
                    classes.Insert(0, s);
                }
            }
            if (classes.Count == 0)
            {
                return;
            }

            // RCA diagnostics: exactly which spec instances become tabs (name/Guid/classTag/icon), so a
            // clone-derived class (Officer clones Sniper's spec) colliding with its template is visible.
            if (OracleMain.DebugLoggingEnabled)
            {
                var sb = new System.Text.StringBuilder("[Oracle] Wiki tabs (" + OracleMain.BuildMarker + "):");
                foreach (SpecializationDef s in classes)
                {
                    sb.Append("\n  ").Append(((UnityEngine.Object)(object)s).name)
                      .Append(" guid=").Append(s.Guid)
                      .Append(" classTag=").Append(
                          (UnityEngine.Object)(object)s.ClassTag != (UnityEngine.Object)null
                              ? (s.ClassTag.className ?? "<null className>") : "<no tag>")
                      .Append(" icon=").Append(
                          (UnityEngine.Object)(object)s.ViewElementDef != (UnityEngine.Object)null
                              ? ((UnityEngine.Object)(object)s.ViewElementDef).name : "<no view>");
                }
                OracleLog.Debug(sb.ToString());
            }

            RectTransform canvasRect = ((UnityEngine.Object)(object)rootCanvas != (UnityEngine.Object)null)
                ? rootCanvas.transform as RectTransform
                : null;

            // Native dual-class cell inputs: the primary row's cell at SecondSpecializationLevel-1 is
            // ALWAYS overridden with the dual-class "+" visuals (HumanAbilityTrackContainer.SetDualSpec:40/67)
            // for every human soldier, hiding whatever def sits in that track slot. Read level + icon LIVE
            // from the same sources the native screen uses. -1 means "no cell is the dual-class cell": if
            // the level cannot be read we omit the overlay rather than guess an index, because a guessed
            // index would blank a REAL perk cell (and hide the dual cell) whenever it is wrong.
            int dualLevel0 = -1;
            try
            {
                dualLevel0 = character.LevelProgression.Def.SecondSpecializationLevel - 1;
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] SecondSpecializationLevel read failed; omitting the dual-class"
                          + " overlay rather than guessing its slot: " + ex.Message);
            }
            Sprite dualIcon = null;
            try
            {
                HumanAbilityTrackContainer container =
                    UnityEngine.Object.FindObjectsOfType<HumanAbilityTrackContainer>().FirstOrDefault();
                if ((UnityEngine.Object)(object)container != (UnityEngine.Object)null
                    && (UnityEngine.Object)(object)container.DualClassAbilityVisuals != (UnityEngine.Object)null)
                {
                    dualIcon = container.DualClassAbilityVisuals.SmallIcon;
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] DualClassAbilityVisuals lookup failed: " + ex.Message);
            }

            // Centered, auto-sizing panel: a VerticalLayoutGroup stacks the tabs row + the (rebuilt) body.
            var panelGo = new GameObject("ClassWikiPanel", typeof(RectTransform), typeof(Image),
                typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            panelGo.transform.SetParent(parent, false);
            var panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = Vector2.zero;
            var panelImg = panelGo.GetComponent<Image>();
            ((Graphic)panelImg).color = new Color(0f, 0.05f, 0.086f, 0.96f);
            panelImg.raycastTarget = true; // eat clicks so they don't fall through to the backdrop
            var panelVlg = panelGo.GetComponent<VerticalLayoutGroup>();
            panelVlg.spacing = RowSpacing;
            panelVlg.padding = new RectOffset((int)Padding, (int)Padding, (int)Padding, (int)Padding);
            panelVlg.childAlignment = TextAnchor.UpperCenter;
            panelVlg.childControlWidth = true;
            panelVlg.childControlHeight = true;
            panelVlg.childForceExpandWidth = true;  // stretch rows to panel width so each row centers its cells
            panelVlg.childForceExpandHeight = false;
            var panelFitter = panelGo.GetComponent<ContentSizeFitter>();
            panelFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            panelFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Row 1 (persistent): the class tabs grid + a per-tab selection marker map.
            var markerMap = new Dictionary<SpecializationDef, GameObject>();
            GameObject tabsRow = BuildRowGrid(panelGo.transform, classes.Count, cellSize);

            // Body (rebuilt on tab switch): holds the class title + rows 2-3.
            var bodyGo = new GameObject("Body",
                typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            bodyGo.transform.SetParent(panelGo.transform, false);
            var bodyVlg = bodyGo.GetComponent<VerticalLayoutGroup>();
            bodyVlg.spacing = RowSpacing;
            bodyVlg.childAlignment = TextAnchor.UpperCenter;
            bodyVlg.childControlWidth = true;
            bodyVlg.childControlHeight = true;
            bodyVlg.childForceExpandWidth = true;
            bodyVlg.childForceExpandHeight = false;
            var bodyFitter = bodyGo.GetComponent<ContentSizeFitter>();
            bodyFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            bodyFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Switch rows 2-3 to `spec` in place and mark its tab selected.
            void SelectTab(SpecializationDef spec)
            {
                try
                {
                    foreach (var kv in markerMap)
                    {
                        if ((UnityEngine.Object)(object)kv.Value != (UnityEngine.Object)null)
                        {
                            kv.Value.SetActive((UnityEngine.Object)(object)kv.Key == (UnityEngine.Object)(object)spec);
                        }
                    }
                    OracleLog.Debug("[Oracle] Wiki tab selected: " + ((UnityEngine.Object)(object)spec).name
                        + " guid=" + spec.Guid);
                    ClearChildren(bodyGo.transform);
                    BuildBodyTitle(bodyGo.transform, ResolveClassTitle(spec));
                    BuildClassTrackRow(bodyGo.transform, spec, character, template, cellSize, canvasRect,
                        rootCanvas, dualLevel0, dualIcon);
                    BuildSlotRow(bodyGo.transform, spec, character, template, cellSize, canvasRect, rootCanvas, panelRt);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                    FitToScreen(panelRt, rootCanvas);
                }
                catch (Exception ex)
                {
                    OracleLog.Debug("[Oracle] PerkWikiPanel.SelectTab failed: " + ex.Message);
                }
            }

            foreach (SpecializationDef spec in classes)
            {
                BuildClassTab(tabsRow.transform, spec, owned.Contains(spec), template, markerMap, SelectTab);
            }

            SelectTab(mainSpec); // default selected tab = the soldier's own main class

            // Row 4 (TFTV only, class-independent -> built ONCE, outside the per-tab body).
            BuildDrillsRow(panelGo.transform, character, template, cellSize, canvasRect, rootCanvas, panelRt);

            // The drills row's length is TFTV's to decide, so only now is the panel's real size known.
            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
            FitToScreen(panelRt, rootCanvas);
        }

        /// <summary>
        /// Row 4 (TFTV only): every drill TFTV registered, alphabetically, as read-only native cells with
        /// the vanilla ability tooltip. Cell state uses the live soldier: bright = available or already
        /// learned (learned also gets the highlight tint), grey = locked. Clicking a drill toggles a text
        /// flyout with its static requirements (class+level, research, proficiency OR-groups) plus — when
        /// locked — TFTV's OWN "why" lines (<see cref="TftvDrillsBridge.GetMissingRequirementDescriptions"/>).
        /// <para>
        /// HARD no-TFTV guarantee: the first line returns before ANY GameObject, label or log is produced,
        /// so with TFTV absent the wiki is byte-for-byte the previous panel.
        /// </para>
        /// </summary>
        private static void BuildDrillsRow(Transform parent, GeoCharacter viewer,
            AbilityTrackSkillEntryElement template, float cellSize, RectTransform canvasRect,
            Canvas rootCanvas, RectTransform panelRt)
        {
            if (!TftvDrillsBridge.DrillsAvailable)
            {
                return; // no TFTV -> no row, no label, no log
            }
            try
            {
                List<DrillRequirementInfo> drills = DrillWikiFormat.SortByName(
                    TftvDrillsBridge.RequirementTable, info => AbilityName(info?.Drill));
                if (drills.Count == 0)
                {
                    return;
                }

                GeoPhoenixFaction faction = null;
                try
                {
                    GeoLevelController level = GameUtl.CurrentLevel()?.GetComponent<GeoLevelController>();
                    faction = (UnityEngine.Object)(object)level != (UnityEngine.Object)null
                        ? level.PhoenixFaction
                        : null;
                }
                catch (Exception ex)
                {
                    OracleLog.Debug("[Oracle] drills row faction lookup failed: " + ex.Message);
                }

                // Label + grid are created LAZILY, on the first drill that actually yields a cell: every
                // drill missing a ViewElementDef would otherwise leave a labelled, empty row on screen.
                GameObject grid = null;

                // One info flyout at a time (same toggle semantics as the random-slot flyout).
                GameObject flyout = null;
                DrillRequirementInfo flyoutInfo = null;

                void ToggleInfo(DrillRequirementInfo info)
                {
                    try
                    {
                        bool wasOpen = (UnityEngine.Object)(object)flyout != (UnityEngine.Object)null;
                        if (wasOpen)
                        {
                            flyout.transform.SetParent(null, false); // detach so layout updates this frame
                            UnityEngine.Object.Destroy(flyout);
                            flyout = null;
                        }
                        if (wasOpen && flyoutInfo == info)
                        {
                            flyoutInfo = null; // second click on the same drill -> just close
                            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                            FitToScreen(panelRt, rootCanvas);
                            return;
                        }
                        flyout = BuildDrillInfoFlyout(parent, DrillInfoText(info, faction, viewer));
                        flyoutInfo = info;
                        LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                        FitToScreen(panelRt, rootCanvas);
                    }
                    catch (Exception ex)
                    {
                        OracleLog.Debug("[Oracle] PerkWikiPanel.ToggleInfo failed: " + ex.Message);
                    }
                }

                foreach (DrillRequirementInfo info in drills)
                {
                    TacticalAbilityDef def = info.Drill;
                    if ((UnityEngine.Object)(object)def == (UnityEngine.Object)null
                        || (UnityEngine.Object)(object)def.ViewElementDef == (UnityEngine.Object)null)
                    {
                        continue;
                    }
                    bool taken = viewer != null && TftvDrillsBridge.CharacterHasDrill(viewer, def) == true;
                    bool unlocked = viewer != null && faction != null
                        && TftvDrillsBridge.IsDrillUnlocked(faction, viewer, def);
                    Sprite icon = def.ViewElementDef.SmallIcon != null
                        ? def.ViewElementDef.SmallIcon
                        : def.ViewElementDef.LargeIcon;
                    if ((UnityEngine.Object)(object)grid == (UnityEngine.Object)null)
                    {
                        BuildRowLabel(parent, Loc.Get(SectionDrillsTerm, SectionDrillsFallback));
                        grid = BuildRowGrid(parent, drills.Count, cellSize);
                    }
                    GameObject cellGo = WikiIconFactory.MakeCell(grid.transform, template, icon, def,
                        taken || unlocked || viewer == null, _tooltip, canvasRect, rootCanvas);
                    if ((UnityEngine.Object)(object)cellGo == (UnityEngine.Object)null)
                    {
                        continue;
                    }
                    if (taken)
                    {
                        CellBackground.ApplyAlways(cellGo.GetComponent<AbilityTrackSkillEntryElement>());
                    }
                    var btn = cellGo.GetComponent<Button>();
                    if ((UnityEngine.Object)(object)btn != (UnityEngine.Object)null)
                    {
                        DrillRequirementInfo captured = info;
                        btn.onClick.AddListener(() => ToggleInfo(captured));
                    }
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.BuildDrillsRow failed: " + ex.Message);
            }
        }

        /// <summary>
        /// The drill flyout body: name, live status (when a soldier context exists), the static
        /// requirements, and TFTV's own missing-requirement lines when the drill is locked for them.
        /// </summary>
        private static string DrillInfoText(DrillRequirementInfo info, GeoPhoenixFaction faction, GeoCharacter viewer)
        {
            var lines = new List<string> { AbilityName(info.Drill) };

            bool taken = viewer != null && TftvDrillsBridge.CharacterHasDrill(viewer, info.Drill) == true;
            bool unlocked = viewer != null && faction != null
                && TftvDrillsBridge.IsDrillUnlocked(faction, viewer, info.Drill);
            if (viewer != null)
            {
                lines.Add(taken
                    ? Loc.Get(DrillTakenTerm, DrillTakenFallback)
                    : unlocked
                        ? Loc.Get(DrillAvailableTerm, DrillAvailableFallback)
                        : Loc.Get(DrillLockedTerm, DrillLockedFallback));
            }

            var gates = new List<KeyValuePair<string, int>>();
            foreach (DrillClassLevelInfo gate in info.ClassLevels)
            {
                string cls = ResolveClassTagTitle(gate.ClassTag);
                gates.Add(new KeyValuePair<string, int>(cls, gate.MinimumLevel));
            }
            var profGroups = new List<IReadOnlyList<string>>();
            foreach (List<TacticalAbilityDef> group in info.ProficiencyGroups)
            {
                var names = new List<string>();
                foreach (TacticalAbilityDef ability in group)
                {
                    names.Add(AbilityName(ability));
                }
                profGroups.Add(names);
            }

            var reqs = new List<string>();
            string classLine = DrillWikiFormat.ClassLevelLine(gates,
                Loc.Get(DrillAnyClassTerm, DrillAnyClassFallback),
                Loc.Get(DrillLevelTerm, DrillLevelFallback));
            if (!string.IsNullOrEmpty(classLine))
            {
                reqs.Add(classLine);
            }
            if (info.RequiredResearchIds.Count > 0)
            {
                // TFTV's own id -> display-name resolution, so the wording matches its Drills UI exactly;
                // an unresolvable id falls back to the raw id (what was always printed).
                var names = new List<string>();
                foreach (string id in info.RequiredResearchIds)
                {
                    names.Add(TftvDrillsBridge.ResearchName(id));
                }
                reqs.Add(Loc.Get(DrillResearchTerm, DrillResearchFallback) + ": "
                         + string.Join(", ", names.ToArray()));
            }
            string profLine = DrillWikiFormat.ProficiencyLine(profGroups, Loc.Get(DrillOrTerm, DrillOrFallback));
            if (!string.IsNullOrEmpty(profLine))
            {
                reqs.Add(profLine);
            }

            lines.Add(reqs.Count == 0
                ? Loc.Get(DrillNoRequirementsTerm, DrillNoRequirementsFallback)
                : Loc.Get(DrillRequirementsTerm, DrillRequirementsFallback) + ":");
            foreach (string req in reqs)
            {
                lines.Add("  - " + req);
            }

            if (viewer != null && !taken && !unlocked)
            {
                if (faction != null && !TftvDrillsBridge.HasFunctioningTrainingFacility(faction))
                {
                    lines.Add("  ! " + Loc.Get(DrillTrainingFacilityTerm, DrillTrainingFacilityFallback));
                }
                // TFTV's own "why is this locked" wording — never re-worded here.
                foreach (string missing in TftvDrillsBridge.GetMissingRequirementDescriptions(faction, viewer, info.Drill))
                {
                    lines.Add("  ! " + missing);
                }
            }
            return string.Join("\n", lines.ToArray());
        }

        /// <summary>Localized ability display name, falling back to the def's object name.</summary>
        private static string AbilityName(TacticalAbilityDef def)
        {
            if ((UnityEngine.Object)(object)def == (UnityEngine.Object)null)
            {
                return null;
            }
            try
            {
                var view = def.ViewElementDef;
                if ((UnityEngine.Object)(object)view != (UnityEngine.Object)null && view.DisplayName1 != null)
                {
                    string s = Loc.Clean(view.DisplayName1.Localize());
                    if (!string.IsNullOrEmpty(s))
                    {
                        return s;
                    }
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.AbilityName failed: " + ex.Message);
            }
            return ((UnityEngine.Object)(object)def).name;
        }

        /// <summary>
        /// Text counterpart of <see cref="BuildSlotFlyout"/>: the same inset shaded sub-panel, holding one
        /// wrapped label instead of a cell grid.
        /// </summary>
        private static GameObject BuildDrillInfoFlyout(Transform parent, string text)
        {
            var holder = new GameObject("DrillInfoFlyout",
                typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            holder.transform.SetParent(parent, false);
            var img = holder.GetComponent<Image>();
            ((Graphic)img).color = new Color(0.03f, 0.10f, 0.15f, 0.95f);
            img.raycastTarget = true; // eat clicks so they don't fall through to the backdrop
            var vlg = holder.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 8, 8);
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = false;
            vlg.childForceExpandHeight = false;
            var fitter = holder.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var textGo = new GameObject("DrillInfoText",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(LayoutElement));
            textGo.transform.SetParent(holder.transform, false);
            var label = textGo.GetComponent<Text>();
            label.text = text;
            label.font = GetTitleFont();
            label.fontSize = 16;
            ((Graphic)label).color = new Color(0.88f, 0.94f, 1f, 1f);
            label.alignment = TextAnchor.UpperLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            textGo.GetComponent<LayoutElement>().preferredWidth = DrillInfoWidth;
            return holder;
        }

        /// <summary>
        /// Create a row container with a wrapping fixed-column <see cref="GridLayoutGroup"/>. The wrap
        /// width is <see cref="MaxRowColumns"/> narrowed to whatever the screen can actually hold at this
        /// cell size (<see cref="_rowAvailableWidth"/>, measured once per panel), so a row of any length —
        /// e.g. every drill TFTV happens to ship — wraps instead of running off the panel.
        /// </summary>
        private static GameObject BuildRowGrid(Transform parent, int count, float cellSize)
        {
            var gridGo = new GameObject("Row", typeof(RectTransform), typeof(GridLayoutGroup));
            gridGo.transform.SetParent(parent, false);
            var grid = gridGo.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(cellSize, cellSize);
            grid.spacing = new Vector2(CellSpacing, CellSpacing);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = Mathf.Max(1, WikiGridLayout.Plan(
                count, cellSize, CellSpacing, MaxRowColumns, _rowAvailableWidth, float.MaxValue).Columns);
            grid.childAlignment = TextAnchor.MiddleCenter; // center cells inside the panel-wide row
            return gridGo;
        }

        /// <summary>
        /// One class tab: a native cell clone showing the class icon (bright if owned, else grey), a hidden
        /// selection-marker underline, and a click that switches the wiki to that class. Guarded.
        /// </summary>
        private static void BuildClassTab(Transform parent, SpecializationDef spec, bool bright,
            AbilityTrackSkillEntryElement template, Dictionary<SpecializationDef, GameObject> markerMap,
            Action<SpecializationDef> onSelect)
        {
            try
            {
                Sprite icon = null;
                var view = spec.ViewElementDef;
                if ((UnityEngine.Object)(object)view != (UnityEngine.Object)null)
                {
                    icon = view.SmallIcon != null ? view.SmallIcon : view.LargeIcon;
                }

                GameObject tab = WikiIconFactory.MakeCell(parent, template, icon, null, bright, null, null, null);
                if ((UnityEngine.Object)(object)tab == (UnityEngine.Object)null)
                {
                    return;
                }

                // Selection marker: a thin accent underline, hidden until this tab is the selected one.
                var markGo = new GameObject("SelMark", typeof(RectTransform), typeof(Image));
                markGo.transform.SetParent(tab.transform, false);
                var mrt = markGo.GetComponent<RectTransform>();
                mrt.anchorMin = new Vector2(0f, 0f);
                mrt.anchorMax = new Vector2(1f, 0f);
                mrt.pivot = new Vector2(0.5f, 0f);
                mrt.offsetMin = new Vector2(2f, -2f);
                mrt.offsetMax = new Vector2(-2f, 4f);
                var mimg = markGo.GetComponent<Image>();
                ((Graphic)mimg).color = new Color(0.36f, 0.72f, 1f, 1f);
                mimg.raycastTarget = false;
                markGo.SetActive(false);
                markerMap[spec] = markGo;

                var btn = tab.GetComponent<Button>();
                if ((UnityEngine.Object)(object)btn != (UnityEngine.Object)null)
                {
                    SpecializationDef captured = spec;
                    btn.onClick.AddListener(() => onSelect(captured));
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.BuildClassTab failed: " + ex.Message);
            }
        }

        /// <summary>Centered class-name title above rows 2-3 (rebuilt on tab switch). Guarded.</summary>
        private static void BuildBodyTitle(Transform parent, string titleText)
        {
            try
            {
                var go = new GameObject("ClassTitle",
                    typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(LayoutElement));
                go.transform.SetParent(parent, false);
                var text = go.GetComponent<Text>();
                text.text = titleText;
                text.font = GetTitleFont();
                text.fontSize = 22;
                ((Graphic)text).color = Color.white;
                text.alignment = TextAnchor.MiddleCenter;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.raycastTarget = false;
                var le = go.GetComponent<LayoutElement>();
                le.minHeight = TitleHeight;
                le.preferredHeight = TitleHeight;
                le.flexibleHeight = 0f;
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.BuildBodyTitle failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Row 2: the class ability track EXACTLY as the native progression row renders it — cell i =
        /// <c>AbilitiesByLevel[i]</c> in level order (AbilityTrackContainerElement.cs:251-261) from the
        /// RUNTIME-first composition (<see cref="ClassPerkProvider.GetClassTrackCells"/>: the same
        /// per-soldier snapshot layer the native screen renders, def only when no soldier of the class
        /// exists), empty slots as inert empty native cells (SetEmpty equivalent, :232-236), and the
        /// SecondSpecializationLevel-1 cell overlaid with the native dual-class "+" visuals exactly like
        /// HumanAbilityTrackContainer.SetDualSpec — the def in that slot is NEVER rendered natively
        /// (TFTV leaves it unconfigured: MainSpecModification.cs:47 "3 = secondary class selector").
        /// No prepend/compaction/dedup. Guarded.
        /// </summary>
        private static void BuildClassTrackRow(Transform parent, SpecializationDef spec, GeoCharacter viewer,
            AbilityTrackSkillEntryElement template, float cellSize, RectTransform canvasRect,
            Canvas rootCanvas, int dualLevel0, Sprite dualIcon)
        {
            try
            {
                List<TacticalAbilityDef> cells = ClassPerkProvider.GetClassTrackCells(spec, viewer, out string source);
                if (cells.Count == 0)
                {
                    return;
                }
                // RCA diagnostics: the exact rendered col -> track-index -> def mapping (col == idx: one
                // cell appended per index in order; GridLayoutGroup lays out by sibling order).
                var map = OracleMain.DebugLoggingEnabled
                    ? new System.Text.StringBuilder("[Oracle] Row2 render for " + ((UnityEngine.Object)(object)spec).name
                        + " (dualLevel0=" + dualLevel0 + ", cells=" + cells.Count + ", source=" + source + "):")
                    : null;
                BuildRowLabel(parent, Loc.Get(SectionClassTerm, SectionClassFallback));
                GameObject grid = BuildRowGrid(parent, cells.Count, cellSize);
                for (int i = 0; i < cells.Count; i++)
                {
                    if (i == dualLevel0)
                    {
                        // Native dual-class cell: the "+" visuals, inert, no tooltip. A missing icon
                        // degrades to an empty bright cell — still never the hidden slot def.
                        WikiIconFactory.MakeCell(grid.transform, template, dualIcon, null, true,
                            null, null, null);
                        map?.Append("\n  col ").Append(i).Append(" -> [DUAL+]");
                        continue;
                    }
                    TacticalAbilityDef def = cells[i];
                    if ((UnityEngine.Object)(object)def == (UnityEngine.Object)null
                        || (UnityEngine.Object)(object)def.ViewElementDef == (UnityEngine.Object)null)
                    {
                        // Empty slot -> inert greyed empty native cell, position preserved.
                        WikiIconFactory.MakeCell(grid.transform, template, null, null, false,
                            null, null, null);
                        map?.Append("\n  col ").Append(i).Append(" -> [EMPTY]");
                        continue;
                    }
                    Sprite icon = def.ViewElementDef.SmallIcon != null
                        ? def.ViewElementDef.SmallIcon
                        : def.ViewElementDef.LargeIcon;
                    WikiIconFactory.MakeCell(grid.transform, template, icon, def, true,
                        _tooltip, canvasRect, rootCanvas);
                    map?.Append("\n  col ").Append(i).Append(" -> ").Append(((UnityEngine.Object)(object)def).name);
                }
                if (map != null)
                {
                    OracleLog.Debug(map.ToString());
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.BuildClassTrackRow failed: " + ex.Message);
            }
        }

        /// <summary>Centered small header label above a cell row. Guarded by callers.</summary>
        private static void BuildRowLabel(Transform parent, string label)
        {
            var headerGo = new GameObject("RowLabel",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(Text), typeof(LayoutElement));
            headerGo.transform.SetParent(parent, false);
            var htext = headerGo.GetComponent<Text>();
            htext.text = label;
            htext.font = GetTitleFont();
            htext.fontSize = 18;
            ((Graphic)htext).color = new Color(0.72f, 0.85f, 1f, 1f);
            htext.alignment = TextAnchor.MiddleCenter;
            htext.horizontalOverflow = HorizontalWrapMode.Overflow;
            htext.verticalOverflow = VerticalWrapMode.Overflow;
            htext.raycastTarget = false;
            var hle = headerGo.GetComponent<LayoutElement>();
            hle.minHeight = RowLabelHeight;
            hle.preferredHeight = RowLabelHeight;
            hle.flexibleHeight = 0f;
        }

        /// <summary>
        /// Row 3: the personal-track SLOTS, native slot semantics on both vanilla and TFTV. One native cell
        /// per slot (<see cref="TftvConfigBridge.PersonalSlotCount"/>): a TFTV FIXED slot shows its
        /// class-fixed perk RUNTIME-FIRST — the def a representative soldier of the class actually carries
        /// in its serialized personal track (what the native screen renders), falling back to the TFTV
        /// config only when no live soldier of the class exists (<see cref="ClassPerkProvider.GetPersonalTrackSlots"/>);
        /// a RANDOM slot (all slots on vanilla) shows an
        /// ANONYMIZED cell — native frame, no icon, a "?" glyph, the rolled-perk highlight tint — whose
        /// click toggles a flyout listing exactly the perks that can roll in THAT slot
        /// (<see cref="PerkWikiPool.ResolveForSlot"/>). One flyout at a time; clicking the same slot again
        /// closes it, another slot switches it, and a tab switch / backdrop Close tears it down with the
        /// body. Guarded.
        /// </summary>
        private static void BuildSlotRow(Transform parent, SpecializationDef spec, GeoCharacter viewer,
            AbilityTrackSkillEntryElement template, float cellSize, RectTransform canvasRect,
            Canvas rootCanvas, RectTransform panelRt)
        {
            try
            {
                int slots = TftvConfigBridge.PersonalSlotCount(viewer);
                if (slots <= 0)
                {
                    return;
                }
                string className = (UnityEngine.Object)(object)spec.ClassTag != (UnityEngine.Object)null
                    ? spec.ClassTag.className
                    : null;

                // Runtime-first fixed-slot source: the native per-soldier progression screen renders the
                // soldier's RUNTIME personal track (a snapshot baked at creation, serialized in the save),
                // which diverges from the current TFTV config for existing soldiers. Resolve a representative
                // soldier's personal track ONCE for this class tab; the TFTV config is the fallback only.
                // Random slots never read runtime (they stay anonymized), so rolled perks never leak here.
                AbilityTrackSlot[] personalSlots =
                    ClassPerkProvider.GetPersonalTrackSlots(spec, viewer, out string runtimeSource,
                        out GeoCharacter representative);
                string viewerFactionKey = (representative ?? viewer)?.OriginalFactionDef?.GetPPName();
                var dbg = OracleMain.DebugLoggingEnabled
                    ? new System.Text.StringBuilder("[Oracle] Row3 render for " + ((UnityEngine.Object)(object)spec).name
                        + " (slots=" + slots + ", runtimeSource=" + runtimeSource + "):")
                    : null;

                BuildRowLabel(parent, Loc.Get(SectionRandomTerm, SectionRandomFallback));
                GameObject grid = BuildRowGrid(parent, slots, cellSize);

                // Flyout state, shared by this row's anonymized cells. Lives in the closure only: the
                // flyout GO is a child of the body, so a tab-switch rebuild or Close destroys it with us.
                GameObject flyout = null;
                int flyoutSlot = -1;

                void ToggleFlyout(int level0)
                {
                    try
                    {
                        bool wasOpen = (UnityEngine.Object)(object)flyout != (UnityEngine.Object)null;
                        if (wasOpen)
                        {
                            flyout.transform.SetParent(null, false); // detach so layout updates this frame
                            UnityEngine.Object.Destroy(flyout);
                            flyout = null;
                        }
                        if (wasOpen && flyoutSlot == level0)
                        {
                            flyoutSlot = -1; // second click on the same slot -> just close
                            LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                            FitToScreen(panelRt, rootCanvas);
                            return;
                        }
                        List<TacticalAbilityDef> pool = PerkWikiPool.ResolveForSlot(level0, className);
                        if (pool == null || pool.Count == 0)
                        {
                            flyoutSlot = -1;
                            return;
                        }
                        flyout = BuildSlotFlyout(parent, pool, template, cellSize, canvasRect, rootCanvas);
                        flyoutSlot = level0;
                        LayoutRebuilder.ForceRebuildLayoutImmediate(panelRt);
                        FitToScreen(panelRt, rootCanvas);
                    }
                    catch (Exception ex)
                    {
                        OracleLog.Debug("[Oracle] PerkWikiPanel.ToggleFlyout failed: " + ex.Message);
                    }
                }

                for (int level0 = 0; level0 < slots; level0++)
                {
                    bool isFixed = TftvConfigBridge.Available && !TftvConfigBridge.IsSlotRandom(level0);
                    if (isFixed)
                    {
                        // Native truth first: the soldier snapshot's cell at this slot index, ignoring
                        // drills and OriginalPerkStore-swapped slots (falling back to the stored original
                        // or TFTV's fixed-perk config for this class + faction).
                        AbilityTrackSlot runtimeSlot = personalSlots != null && level0 < personalSlots.Length
                            ? personalSlots[level0]
                            : null;
                        TacticalAbilityDef runtimeDef = runtimeSlot?.Ability;
                        bool allowConfigFallback = true;
                        if ((UnityEngine.Object)(object)runtimeDef != (UnityEngine.Object)null && representative != null)
                        {
                            string storedOrigName = OriginalPerkStore.GetOriginalDefName(
                                (int)representative.Id, level0, PerkSwapper.TrackKey(runtimeSlot), runtimeDef.name);
                            if (!string.IsNullOrEmpty(storedOrigName))
                            {
                                runtimeDef = TftvConfigBridge.ResolveDefByName(storedOrigName);
                                allowConfigFallback = false;
                            }
                            else if (TftvDrillsBridge.IsDrill(runtimeDef))
                            {
                                runtimeDef = null;
                                allowConfigFallback = TftvConfigBridge.CanRecoverTftvFixedSlot(representative);
                            }
                        }
                        bool hasRuntime = (UnityEngine.Object)(object)runtimeDef != (UnityEngine.Object)null
                            && (UnityEngine.Object)(object)runtimeDef.ViewElementDef != (UnityEngine.Object)null;
                        TacticalAbilityDef configDef = null;
                        if (!hasRuntime && allowConfigFallback)
                        {
                            TftvConfigBridge.TryGetTftvFixedPerk(level0, className, viewerFactionKey, out configDef);
                        }
                        TacticalAbilityDef def = hasRuntime ? runtimeDef : configDef;
                        dbg?.Append("\n  slot ").Append(level0).Append(" [fixed] config=")
                            .Append(DefName(configDef)).Append(" runtime=").Append(DefName(runtimeDef))
                            .Append(" -> ").Append(hasRuntime ? runtimeSource : (allowConfigFallback ? "config" : "none"));

                        if ((UnityEngine.Object)(object)def != (UnityEngine.Object)null
                            && (UnityEngine.Object)(object)def.ViewElementDef != (UnityEngine.Object)null)
                        {
                            Sprite icon = def.ViewElementDef.SmallIcon != null
                                ? def.ViewElementDef.SmallIcon
                                : def.ViewElementDef.LargeIcon;
                            WikiIconFactory.MakeCell(grid.transform, template, icon, def, true,
                                _tooltip, canvasRect, rootCanvas);
                        }
                        else
                        {
                            // Fixed slot with no perk for this class (modded class not in TFTV's map):
                            // an inert greyed empty native cell keeps the slot count honest.
                            WikiIconFactory.MakeCell(grid.transform, template, null, null, false,
                                null, null, null);
                        }
                        continue;
                    }

                    dbg?.Append("\n  slot ").Append(level0).Append(" [random] anonymized");

                    // Random slot -> anonymized clickable cell opening this slot's roll pool.
                    GameObject cellGo = WikiIconFactory.MakeCell(grid.transform, template, null, null, true,
                        null, null, null);
                    if ((UnityEngine.Object)(object)cellGo == (UnityEngine.Object)null)
                    {
                        continue;
                    }
                    AnonymizeCell(cellGo, cellSize);
                    var btn = cellGo.GetComponent<Button>();
                    if ((UnityEngine.Object)(object)btn != (UnityEngine.Object)null)
                    {
                        int captured = level0;
                        btn.onClick.AddListener(() => ToggleFlyout(captured));
                    }
                }
                if (dbg != null)
                {
                    OracleLog.Debug(dbg.ToString());
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.BuildSlotRow failed: " + ex.Message);
            }
        }

        /// <summary>Def name for the Row3 diagnostics, or "[null]" when the def is absent.</summary>
        private static string DefName(TacticalAbilityDef def)
            => (UnityEngine.Object)(object)def != (UnityEngine.Object)null
                ? ((UnityEngine.Object)(object)def).name
                : "[null]";

        /// <summary>
        /// Turn a native cell clone into the anonymized "random slot" look: the rolled-perk highlight tint
        /// (always on — it marks slot semantics, not a preference) plus a centered "?" glyph. Guarded.
        /// </summary>
        private static void AnonymizeCell(GameObject cellGo, float cellSize)
        {
            try
            {
                CellBackground.ApplyAlways(cellGo.GetComponent<AbilityTrackSkillEntryElement>());

                var qGo = new GameObject("QMark", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                qGo.transform.SetParent(cellGo.transform, false);
                StretchFull(qGo.GetComponent<RectTransform>());
                var q = qGo.GetComponent<Text>();
                q.text = "?";
                q.font = GetTitleFont();
                q.fontSize = Mathf.Max(20, Mathf.RoundToInt(cellSize * 0.45f));
                ((Graphic)q).color = new Color(0.85f, 0.92f, 1f, 0.95f);
                q.alignment = TextAnchor.MiddleCenter;
                q.horizontalOverflow = HorizontalWrapMode.Overflow;
                q.verticalOverflow = VerticalWrapMode.Overflow;
                q.raycastTarget = false;
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.AnonymizeCell failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Expanding sub-panel under the slot row: a slightly inset background holding a wrapping grid of
        /// the perks that can roll in ONE slot (same native cells + vanilla tooltips, read-only).
        /// </summary>
        private static GameObject BuildSlotFlyout(Transform parent, List<TacticalAbilityDef> defs,
            AbilityTrackSkillEntryElement template, float cellSize, RectTransform canvasRect,
            Canvas rootCanvas)
        {
            var holder = new GameObject("SlotFlyout",
                typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            holder.transform.SetParent(parent, false);
            var img = holder.GetComponent<Image>();
            ((Graphic)img).color = new Color(0.03f, 0.10f, 0.15f, 0.95f); // inset shade against the panel bg
            img.raycastTarget = true; // eat clicks so they don't fall through to the backdrop
            var vlg = holder.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = CellSpacing;
            vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var fitter = holder.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            GameObject grid = BuildRowGrid(holder.transform, defs.Count, cellSize);
            foreach (TacticalAbilityDef def in defs)
            {
                if ((UnityEngine.Object)(object)def == (UnityEngine.Object)null
                    || (UnityEngine.Object)(object)def.ViewElementDef == (UnityEngine.Object)null)
                {
                    continue;
                }
                Sprite icon = def.ViewElementDef.SmallIcon != null
                    ? def.ViewElementDef.SmallIcon
                    : def.ViewElementDef.LargeIcon;
                WikiIconFactory.MakeCell(grid.transform, template, icon, def, true,
                    _tooltip, canvasRect, rootCanvas);
            }
            return holder;
        }

        /// <summary>Detach + destroy every child of <paramref name="t"/> so a rebuild starts clean.</summary>
        private static void ClearChildren(Transform t)
        {
            for (int i = t.childCount - 1; i >= 0; i--)
            {
                Transform c = t.GetChild(i);
                c.SetParent(null, false); // detach now so sibling order is clean before the deferred Destroy
                UnityEngine.Object.Destroy(c.gameObject);
            }
        }

        /// <summary>
        /// RCA diagnostics: dump ground truth next to what the wiki will render — the opened soldier's
        /// RUNTIME primary track (exactly what the native progression row shows, minus the SetDualSpec "+"
        /// overlay) and the DEF-level track of their main spec (what the wiki reads). A mismatch between
        /// the two = per-soldier runtime divergence; a mismatch between the native screen and BOTH = the
        /// wiki is fine and the visual bug is elsewhere. No-op unless debug logging is enabled. Guarded.
        /// </summary>
        private static void LogNativeTrackComparison(GeoCharacter character, SpecializationDef mainSpec)
        {
            if (!OracleMain.DebugLoggingEnabled)
            {
                return;
            }
            try
            {
                var sb = new System.Text.StringBuilder("[Oracle] Wiki open (" + OracleMain.BuildMarker + ") soldier mainSpec="
                    + ((UnityEngine.Object)(object)mainSpec).name + " guid=" + mainSpec.Guid);

                AbilityTrack runtime = null;
                foreach (AbilityTrack t in character.Progression.AbilityTracks)
                {
                    if (t != null && t.Source == AbilityTrackSource.PrimaryClass)
                    {
                        runtime = t;
                        break;
                    }
                }
                sb.Append("\n  RUNTIME primary track: ");
                AppendTrack(sb, runtime?.AbilitiesByLevel);
                sb.Append("\n  DEF track (wiki source): ");
                AppendTrack(sb, (UnityEngine.Object)(object)mainSpec.AbilityTrack != (UnityEngine.Object)null
                    ? mainSpec.AbilityTrack.AbilitiesByLevel
                    : null);
                OracleLog.Debug(sb.ToString());
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] LogNativeTrackComparison failed: " + ex.Message);
            }
        }

        /// <summary>Append "idx:defName" pairs (or [null]) for a slot array to the diagnostics line.</summary>
        private static void AppendTrack(System.Text.StringBuilder sb, AbilityTrackSlot[] slots)
        {
            if (slots == null)
            {
                sb.Append("<none>");
                return;
            }
            for (int i = 0; i < slots.Length; i++)
            {
                TacticalAbilityDef a = slots[i]?.Ability;
                sb.Append(i).Append(':')
                  .Append((UnityEngine.Object)(object)a != (UnityEngine.Object)null
                      ? ((UnityEngine.Object)(object)a).name : "[null]")
                  .Append(i + 1 < slots.Length ? "  " : "");
            }
        }

        /// <summary>
        /// Find a live native <see cref="AbilityTrackSkillEntryElement"/> in the open progression screen to
        /// clone (any active cell with a SkillIcon, excluding our own clones). Returns null if none is active.
        /// </summary>
        private static AbilityTrackSkillEntryElement FindTemplateCell()
        {
            try
            {
                foreach (AbilityTrackSkillEntryElement c in
                         UnityEngine.Object.FindObjectsOfType<AbilityTrackSkillEntryElement>())
                {
                    if ((UnityEngine.Object)(object)c != (UnityEngine.Object)null
                        && (UnityEngine.Object)(object)c.SkillIcon != (UnityEngine.Object)null
                        && !((Component)c).gameObject.name.StartsWith(
                            WikiIconFactory.CloneNamePrefix, StringComparison.Ordinal))
                    {
                        return c;
                    }
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.FindTemplateCell failed: " + ex.Message);
            }
            return null;
        }

        /// <summary>Localized class display name for a drill class gate; falls back to technical className.</summary>
        private static string ResolveClassTagTitle(ClassTagDef classTag)
        {
            if ((UnityEngine.Object)(object)classTag == (UnityEngine.Object)null)
            {
                return null;
            }
            try
            {
                foreach (SpecializationDef spec in ClassPerkProvider.GetPlayableClasses())
                {
                    if ((UnityEngine.Object)(object)spec != (UnityEngine.Object)null
                        && (UnityEngine.Object)(object)spec.ClassTag == (UnityEngine.Object)(object)classTag)
                    {
                        return ResolveClassTitle(spec);
                    }
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.ResolveClassTagTitle failed: " + ex.Message);
            }
            return classTag.className;
        }

        /// <summary>Localized class display name for the popup title; falls back to the class name.</summary>
        private static string ResolveClassTitle(SpecializationDef spec)
        {
            try
            {
                var view = spec.ViewElementDef;
                if ((UnityEngine.Object)(object)view != (UnityEngine.Object)null && view.DisplayName1 != null)
                {
                    string s = view.DisplayName1.Localize();
                    if (!string.IsNullOrEmpty(s))
                    {
                        return s;
                    }
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.ResolveClassTitle failed: " + ex.Message);
            }
            return (UnityEngine.Object)(object)spec.ClassTag != (UnityEngine.Object)null
                ? spec.ClassTag.className
                : Loc.Get(TitleTerm, TitleFallback);
        }

        /// <summary>Destroy the live instance, if any. Safe to call when nothing is open.</summary>
        public static void Close()
        {
            // Destroying the wrapper tears down the tooltip clone it parents; fall back to the clone
            // itself if the wrapper is somehow absent.
            if ((UnityEngine.Object)(object)_tooltipLayer != (UnityEngine.Object)null)
            {
                UnityEngine.Object.Destroy(_tooltipLayer);
            }
            else if ((UnityEngine.Object)(object)_tooltipGo != (UnityEngine.Object)null)
            {
                UnityEngine.Object.Destroy(_tooltipGo);
            }
            _tooltipLayer = null;
            _tooltipGo = null;
            _tooltip = null;
            // The shared tooltip clone is now destroyed; re-arm priming so the next panel's fresh clone
            // gets primed on its first hover (the static flag would otherwise stay true for the process).
            WikiAbilityTooltipTrigger.ResetPriming();

            if ((UnityEngine.Object)(object)_root != (UnityEngine.Object)null)
            {
                UnityEngine.Object.Destroy(_root);
            }
            _root = null;
            _rootGroup = null;
            ActiveSwapContext = null;
            OpenedFromSubclassPicker = false;
        }

        private static void BuildPanel(Transform parent, List<TacticalAbilityDef> defs, Canvas rootCanvas,
            PerkSwapContext swapContext, string titleTerm, string titleFallback)
        {
            // Try to resolve a live native cell to clone (so cells look exactly like the game's). If found,
            // measure its on-screen size and render native clones; otherwise fall back to custom icons.
            AbilityTrackSkillEntryElement template = ResolveTemplateCell(swapContext);
            AbilityTrackSlot slot = swapContext != null ? swapContext.Slot : null;
            bool useNative = (UnityEngine.Object)(object)template != (UnityEngine.Object)null && slot != null;
            float cellSize = useNative ? MeasureCellSize(template) : CellSize;

            // ADAPTIVE grid: the candidate count is live (TFTV drills + the stored original are appended
            // to the pool), so columns/rows/cell size are derived from that count and the area the screen
            // actually offers — never from a fixed row/column budget. A vanilla-sized pool still resolves
            // to the preferred Columns at the measured native cell size, i.e. renders exactly as before.
            MeasureAvailableArea(rootCanvas, out float availableWidth, out float availableHeight);
            WikiGridPlan plan = WikiGridLayout.Plan(defs.Count, cellSize, CellSpacing, Columns,
                availableWidth, availableHeight);
            int columns = Mathf.Max(1, plan.Columns);
            if (plan.CellSize > 0f)
            {
                cellSize = plan.CellSize;
            }

            // Centered panel sized to the resolved grid; the viewport is clamped to the free screen height
            // and the content scrolls when even the smallest cells cannot fit (unbounded drill counts).
            float gridWidth = plan.Width > 0f ? plan.Width : cellSize;
            float gridHeight = plan.Height > 0f ? plan.Height : cellSize;
            float panelWidth = gridWidth + 2f * Padding;
            float viewportHeight = Mathf.Min(gridHeight, availableHeight) + 2f * Padding;
            float panelHeight = viewportHeight + TitleHeight;

            var panelGo = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panelGo.transform.SetParent(parent, false);
            var panelRt = panelGo.GetComponent<RectTransform>();
            panelRt.anchorMin = new Vector2(0.5f, 0.5f);
            panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(panelWidth, panelHeight);
            panelRt.anchoredPosition = Vector2.zero;
            var panelImg = panelGo.GetComponent<Image>();
            ((Graphic)panelImg).color = new Color(0f, 0.05f, 0.086f, 0.96f);
            panelImg.raycastTarget = true; // eat clicks so they don't fall through to the backdrop

            // Fixed title strip across the panel top (does NOT scroll with the grid below it).
            BuildTitle(panelGo.transform, titleTerm, titleFallback);

            // Viewport (mask) + scrollable content holding the grid; sits BELOW the title strip.
            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportGo.transform.SetParent(panelGo.transform, false);
            var viewportRt = viewportGo.GetComponent<RectTransform>();
            viewportRt.anchorMin = Vector2.zero;
            viewportRt.anchorMax = Vector2.one;
            viewportRt.offsetMin = new Vector2(Padding, Padding);
            viewportRt.offsetMax = new Vector2(-Padding, -TitleHeight); // leave room for the title strip
            var viewportImg = viewportGo.GetComponent<Image>();
            ((Graphic)viewportImg).color = new Color(1f, 1f, 1f, 0f);
            viewportImg.raycastTarget = true;

            var scroll = panelGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.viewport = viewportRt;
            scroll.scrollSensitivity = 30f;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            scroll.content = contentRt;

            var grid = contentGo.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(cellSize, cellSize);
            grid.spacing = new Vector2(CellSpacing, CellSpacing);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = columns;
            grid.childAlignment = TextAnchor.UpperCenter;

            var fitter = contentGo.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Canvas RectTransform for cursor->local mapping inside the triggers.
            RectTransform canvasRect = ((UnityEngine.Object)(object)rootCanvas != (UnityEngine.Object)null)
                ? rootCanvas.transform as RectTransform
                : null;

            // Cell markers: what the slot holds right now, and what it originally held (the revert target,
            // resolved when the wiki was opened — see OnCancelInputHandlerPatch). Both null on the
            // view-only wikis, which then render exactly as before.
            TacticalAbilityDef currentDef = slot != null ? slot.Ability : null;
            TacticalAbilityDef originalDef = swapContext != null ? swapContext.OriginalDef : null;

            // Verdicts for the WHOLE grid, gathered once (owned set, scheduled scan, drill safety answers)
            // instead of per cell. A candidate the gate would refuse must LOOK refused: it renders in the
            // dim "not a choice" state and is handed a null swap context, so its click is explicitly inert
            // instead of silently eaten. Null on a view-only wiki -> every cell renders as before.
            PerkSwapper.GridVerdicts verdicts = (OracleMain.AllowPerkSwap && swapContext != null)
                ? PerkSwapper.GridVerdicts.Build(swapContext)
                : null;

            foreach (TacticalAbilityDef def in defs)
            {
                bool isCurrent = ReferenceEquals(def, currentDef);
                PerkSwapVerdict verdict = verdicts != null ? verdicts.Evaluate(def) : PerkSwapVerdict.Allow;
                bool allowed = verdict == PerkSwapVerdict.Allow;
                if (useNative)
                {
                    WikiIconFactory.MakeNative(contentGo.transform, def, template, slot,
                        _tooltip, canvasRect, rootCanvas, allowed ? swapContext : null,
                        isCurrent: isCurrent,
                        isOriginal: ReferenceEquals(def, originalDef),
                        dim: PerkSwapDecision.DimsCell(isCurrent, verdict));
                }
                else
                {
                    WikiIconFactory.Make(contentGo.transform, def, _tooltip, canvasRect, rootCanvas,
                        allowed ? swapContext : null);
                }
            }
        }

        /// <summary>
        /// Find a live native <see cref="AbilityTrackSkillEntryElement"/> from the progression module to use
        /// as a clone template. Prefers a Personal cell that currently shows an ability (closest match to the
        /// candidate cells); falls back to any cell. Returns null if none is reachable.
        /// </summary>
        private static AbilityTrackSkillEntryElement ResolveTemplateCell(PerkSwapContext swapContext)
        {
            try
            {
                if (swapContext == null
                    || (UnityEngine.Object)(object)swapContext.Module == (UnityEngine.Object)null)
                {
                    return null;
                }

                AbilityTrackSkillEntryElement[] cells =
                    swapContext.Module.GetComponentsInChildren<AbilityTrackSkillEntryElement>(true);
                if (cells == null || cells.Length == 0)
                {
                    return null;
                }

                // Prefer a Personal cell with a real ability already shown.
                AbilityTrackSkillEntryElement best = cells.FirstOrDefault(c =>
                    (UnityEngine.Object)(object)c != (UnityEngine.Object)null
                    && c.TrackSource == AbilityTrackSource.Personal
                    && (UnityEngine.Object)(object)c.AbilityDef != (UnityEngine.Object)null);
                if ((UnityEngine.Object)(object)best != (UnityEngine.Object)null)
                {
                    return best;
                }

                return cells.FirstOrDefault(c => (UnityEngine.Object)(object)c != (UnityEngine.Object)null);
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.ResolveTemplateCell failed: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// The area a wiki grid may occupy, in root-canvas units: the canvas rect minus the screen margin,
        /// the panel padding and (vertically) the fixed title strip. Falls back to width 0 / height
        /// <see cref="MaxPanelHeight"/> when the canvas has not been laid out — width 0 makes
        /// <see cref="WikiGridLayout"/> keep the preferred shape, i.e. the pre-adaptive behaviour.
        /// </summary>
        private static void MeasureAvailableArea(Canvas rootCanvas, out float width, out float height)
        {
            width = 0f;
            height = MaxPanelHeight;
            try
            {
                RectTransform rt = (UnityEngine.Object)(object)rootCanvas != (UnityEngine.Object)null
                    ? rootCanvas.transform as RectTransform
                    : null;
                if ((UnityEngine.Object)(object)rt != (UnityEngine.Object)null
                    && rt.rect.width > 1f && rt.rect.height > 1f)
                {
                    width = rt.rect.width * ScreenFill - 2f * Padding;
                    height = rt.rect.height * ScreenFill - 2f * Padding - TitleHeight;
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.MeasureAvailableArea failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Shrink an auto-sized panel uniformly until it fits the screen. The class wiki stacks a live
        /// number of rows (class tabs, the selected track, the random pool and every TFTV drill), so its
        /// content height is not knowable up front; a uniform localScale is the game's own way of fitting
        /// an over-tall layout and keeps every native cell proportion intact. Never scales UP.
        /// </summary>
        private static void FitToScreen(RectTransform panelRt, Canvas rootCanvas)
        {
            try
            {
                RectTransform rt = (UnityEngine.Object)(object)rootCanvas != (UnityEngine.Object)null
                    ? rootCanvas.transform as RectTransform
                    : null;
                if ((UnityEngine.Object)(object)rt == (UnityEngine.Object)null
                    || (UnityEngine.Object)(object)panelRt == (UnityEngine.Object)null
                    || panelRt.rect.width <= 1f || panelRt.rect.height <= 1f)
                {
                    return;
                }
                float scale = Mathf.Min(1f,
                    rt.rect.width * ScreenFill / panelRt.rect.width,
                    rt.rect.height * ScreenFill / panelRt.rect.height);
                panelRt.localScale = new Vector3(scale, scale, 1f);
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.FitToScreen failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Measure a native cell's on-screen square size from its <see cref="RectTransform"/>. Falls back to
        /// the constant <see cref="CellSize"/> if the rect has not been laid out (width &lt;= 0).
        /// </summary>
        private static float MeasureCellSize(AbilityTrackSkillEntryElement template)
        {
            try
            {
                var rt = ((Component)template).GetComponent<RectTransform>();
                if ((UnityEngine.Object)(object)rt != (UnityEngine.Object)null)
                {
                    float w = rt.rect.width;
                    float h = rt.rect.height;
                    float size = Mathf.Max(w, h);
                    if (size > 1f)
                    {
                        return size;
                    }
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.MeasureCellSize failed: " + ex.Message);
            }
            return CellSize;
        }

        /// <summary>
        /// Instantiate a single live <see cref="GeoRosterAbilityDetailTooltip"/> from any in-scene
        /// template, parented under a full-screen sorting WRAPPER (own overrideSorting Canvas at
        /// <paramref name="sortingOrder"/>) so the tooltip always draws above the host surface. The Canvas
        /// lives on the wrapper, NEVER on the tooltip root — a Canvas there breaks the native
        /// ContentSizeFitter word-wrap. The wrapper is full-stretch (its rect == the root-canvas rect), so
        /// the trigger's canvas-local positioning math is unchanged. Scaled to Vector3.one (full size).
        /// Wrapper stored in <see cref="_tooltipLayer"/>, clone in <see cref="_tooltip"/>; both torn down in
        /// <see cref="Close"/>. Fully guarded: a missing template just leaves icons tooltip-less.
        /// </summary>
        private static void CreateTooltipClone(Transform rootParent, int sortingOrder)
        {
            try
            {
                // Clone a PRISTINE native tooltip. Must skip the mod's own repurposed clones (see
                // WikiIconFactory.FindNativeTooltipTemplate): inside the dual-class picker the progression
                // tooltip GO is inactive, so a plain lookup could otherwise pick EventOutcomeTooltip's
                // title-less, wrap-disabled clone and the class-perk tooltip would overflow / look custom.
                var template = WikiIconFactory.FindNativeTooltipTemplate();
                if ((UnityEngine.Object)(object)template == (UnityEngine.Object)null)
                {
                    return;
                }

                // Full-screen sorting wrapper: overrideSorting lifts the tooltip above the panel, the modal
                // and any nested sorting canvas. Full-stretch => wrapper rect == root-canvas rect, so the
                // trigger keeps positioning the clone in the same (canvas-local) space.
                var layer = new GameObject("RolledPerkWikiTooltipLayer", typeof(RectTransform));
                layer.transform.SetParent(rootParent, false);
                var layerRt = layer.GetComponent<RectTransform>();
                layerRt.anchorMin = Vector2.zero;
                layerRt.anchorMax = Vector2.one;
                layerRt.offsetMin = Vector2.zero;
                layerRt.offsetMax = Vector2.zero;
                var layerCanvas = layer.AddComponent<Canvas>();
                layerCanvas.overrideSorting = true;
                layerCanvas.sortingOrder = sortingOrder;
                _tooltipLayer = layer;

                _tooltipGo = UnityEngine.Object.Instantiate(template.gameObject, layer.transform, false);
                var tipCg = _tooltipGo.GetComponent<CanvasGroup>() ?? _tooltipGo.AddComponent<CanvasGroup>();
                tipCg.blocksRaycasts = false; // purely visual; no GraphicRaycaster on the wrapper
                tipCg.interactable = false;
                _tooltipGo.name = "RolledPerkWikiAbilityTooltip";
                _tooltipGo.transform.localScale = Vector3.one; // full size (NOT 0.5)
                _tooltipGo.SetActive(false);
                _tooltip = _tooltipGo.GetComponent<GeoRosterAbilityDetailTooltip>();
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.CreateTooltipClone failed: " + ex.Message);
                if ((UnityEngine.Object)(object)_tooltipLayer != (UnityEngine.Object)null)
                {
                    UnityEngine.Object.Destroy(_tooltipLayer);
                }
                _tooltipLayer = null;
                _tooltipGo = null;
                _tooltip = null;
            }
        }

        /// <summary>
        /// Fixed (non-scrolling) title bar pinned to the top of the panel. A thin dark header bar
        /// behind a centered game-styled label. Fully guarded; failure leaves the panel intact.
        /// </summary>
        private static void BuildTitle(Transform panel, string titleTerm, string titleFallback)
            => BuildTitleText(panel, Loc.Get(titleTerm, titleFallback));

        /// <summary>Same fixed title bar as <see cref="BuildTitle"/> but for an already-resolved string.</summary>
        private static void BuildTitleText(Transform panel, string titleText)
        {
            try
            {
                // Thin dark header bar behind the title to match the game's framed look.
                var barGo = new GameObject("TitleBar", typeof(RectTransform), typeof(Image));
                barGo.transform.SetParent(panel, false);
                var barRt = barGo.GetComponent<RectTransform>();
                barRt.anchorMin = new Vector2(0f, 1f);
                barRt.anchorMax = new Vector2(1f, 1f);
                barRt.pivot = new Vector2(0.5f, 1f);
                barRt.offsetMin = new Vector2(0f, -TitleHeight);
                barRt.offsetMax = new Vector2(0f, 0f);
                var barImg = barGo.GetComponent<Image>();
                ((Graphic)barImg).color = new Color(0.086f, 0.133f, 0.165f, 1f); // ~#16222a
                barImg.raycastTarget = true; // part of the panel; eat clicks

                var textGo = new GameObject("TitleText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                textGo.transform.SetParent(barGo.transform, false);
                StretchFull(textGo.GetComponent<RectTransform>());
                var text = textGo.GetComponent<Text>();
                text.text = titleText;
                text.font = GetTitleFont();
                text.fontSize = 22;
                ((Graphic)text).color = Color.white;
                text.alignment = TextAnchor.MiddleCenter;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.supportRichText = true;
                text.raycastTarget = false;
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.BuildTitle failed: " + ex.Message);
            }
        }

        /// <summary>The game's Phoenixpedia entry-title font, cached; Arial fallback if unavailable.</summary>
        private static Font GetTitleFont()
        {
            if ((UnityEngine.Object)(object)_titleFont != (UnityEngine.Object)null)
            {
                return _titleFont;
            }
            try
            {
                Font native = GameUtl.CurrentLevel()
                    .GetComponent<GeoLevelController>()
                    .View.GeoscapeModules.PhoenixpediaModule.EntryTitle.font;
                if ((UnityEngine.Object)(object)native != (UnityEngine.Object)null)
                {
                    _titleFont = native;
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] PerkWikiPanel.GetTitleFont failed: " + ex.Message);
            }
            if ((UnityEngine.Object)(object)_titleFont == (UnityEngine.Object)null)
            {
                _titleFont = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            return _titleFont;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
