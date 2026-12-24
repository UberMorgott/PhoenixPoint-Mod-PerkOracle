using System;
using System.Globalization;
using Base.Core;
using HarmonyLib;
using I2.Loc;
using PhoenixPoint.Common.Core;
using PhoenixPoint.Common.Utils;
using PhoenixPoint.Common.View.ViewControllers;
using PhoenixPoint.Geoscape.Levels;
using PhoenixPoint.Geoscape.View;
using PhoenixPoint.Geoscape.View.ViewControllers.Modal;
using PhoenixPoint.Tactical.Entities.Abilities;
using UnityEngine;
using UnityEngine.UI;

namespace Morgott.Oracle
{
    /// <summary>
    /// "Are you sure?" step in front of every wiki perk swap, drawn with the game's OWN confirm-buy
    /// dialog (<see cref="ConfirmBuyAbilityDataBind"/> behind
    /// <c>ModalType.CharacterProgressionConfirmCharacter</c>, the same modal vanilla uses at
    /// <c>UIStateEditSoldier.cs:690-708</c>). Nothing is drawn by the mod and nothing is borrowed from
    /// TFTV, so the popup looks native with or without TFTV installed.
    ///
    /// PRICE DISPLAY: the binder prints <c>data.Ability.CharacterProgressionData.SkillPointCost</c>
    /// (ConfirmBuyAbilityDataBind.cs:65) — a field of the SHARED ability def. We do NOT overwrite it.
    /// The value is read exactly once, in <c>ModalShowHandler</c>, straight into
    /// <c>SPCostText.text</c> (:77), so <see cref="PriceLabelPatch"/> simply re-writes that one label
    /// afterwards, using the binder's own <c>SpTextPattern</c>. The shared def is therefore never
    /// mutated and there is no restore path to get wrong — no scene unload, stack replacement,
    /// destroyed modal or disabled mod can leave an ability permanently mispriced.
    /// (TFTV mutates the def instead — DrillsUI.Helpers.cs:173-179/199-203/218-221 — and needs a flag
    /// plus a catch to put it back.)
    /// </summary>
    internal static class SwapConfirmModal
    {
        private static readonly SwapConfirmState _state = new SwapConfirmState();
        private static TacticalAbilityDef _ability;   // the def OUR popup is showing
        private static int _cost;                     // SP we will actually charge
        private static UIModal _modal;                // captured once the popup is really on screen

        /// <summary>
        /// True while our confirm popup is up. The wiki's Esc/RMB seam
        /// (<see cref="OnCancelInputHandlerPatch"/>) stands down while it is set, so a cancel goes to the
        /// modal (which owns the top of the geoscape state stack) instead of closing the wiki underneath it.
        ///
        /// SELF-HEALING: once the popup has actually been shown we hold its <see cref="UIModal"/>, so a
        /// read that finds it hidden or destroyed clears the flag on the spot. A modal that goes away
        /// without our callback running (scene unload, stack teardown) therefore cannot leave cancel
        /// input swallowed forever.
        /// </summary>
        internal static bool Pending
        {
            get
            {
                // (object) test = "we captured a modal"; the Unity test = "...and it has been destroyed".
                if (_state.Busy && (object)_modal != null
                    && ((UnityEngine.Object)_modal == (UnityEngine.Object)null || !_modal.IsShown()))
                {
                    Clear();
                }
                return _state.Busy;
            }
        }

        /// <summary>Forget the pending popup and give the wiki back. Idempotent, never throws.</summary>
        internal static void Clear()
        {
            _state.Reset();
            Release();
        }

        /// <summary>Drop the per-request state and un-blank the wiki underneath. Never throws.</summary>
        private static void Release()
        {
            _ability = null;
            _modal = null;
            PerkWikiPanel.SetModalBlocked(false);
        }

        /// <summary>
        /// Show the confirmation for replacing <paramref name="ctx"/>'s slot perk with
        /// <paramref name="chosen"/> at <paramref name="spCost"/> skill points, running
        /// <paramref name="onConfirm"/> only if the player confirms.
        ///
        /// Returns <see cref="SwapShowOutcome.CannotShow"/> when no popup is possible (no geoscape view,
        /// stale swap context, or the binder's unconditional dereferences — ConfirmBuyAbilityDataBind.cs
        /// :65/78-80 — would throw); the caller must abort cleanly and NEVER swap unconfirmed.
        /// A click arriving while another popup is unanswered returns <see cref="SwapShowOutcome.Busy"/>
        /// and is simply dropped.
        /// </summary>
        public static SwapShowOutcome TryShow(PerkSwapContext ctx, TacticalAbilityDef chosen, int spCost,
            Action onConfirm)
        {
            int token = 0;
            bool opened = false;
            try
            {
                if (Pending)
                {
                    return SwapShowOutcome.Busy; // self-healing read; one popup at a time
                }
                if (!PerkSwapper.IsContextStillLive(ctx)
                    || (UnityEngine.Object)(object)chosen == (UnityEngine.Object)null || onConfirm == null)
                {
                    return SwapShowOutcome.CannotShow;
                }

                // The binder dereferences these with no null checks: Ability.CharacterProgressionData
                // (:65), Ability.ViewElementDef.LargeIcon / .DisplayName1 (:78-79) and
                // AbilitySlot.Ability (:80). A missing one would throw inside the game's modal state —
                // fall back to the immediate swap instead.
                var view = chosen.ViewElementDef;
                if ((UnityEngine.Object)(object)view == (UnityEngine.Object)null
                    || (UnityEngine.Object)(object)view.LargeIcon == (UnityEngine.Object)null
                    || (UnityEngine.Object)(object)ctx.Slot.Ability == (UnityEngine.Object)null
                    || (UnityEngine.Object)(object)chosen.CharacterProgressionData == (UnityEngine.Object)null)
                {
                    return SwapShowOutcome.CannotShow;
                }

                GeoscapeView geoView = GameUtl.CurrentLevel()?.GetComponent<GeoLevelController>()?.View;
                if ((UnityEngine.Object)(object)geoView == (UnityEngine.Object)null)
                {
                    return SwapShowOutcome.CannotShow;
                }

                var data = new ConfirmBuyAbilityDataBind.Data
                {
                    Progression = ctx.Character.Progression,
                    AbilitySlot = ctx.Slot,
                    Ability = chosen,
                    CostType = ResourceType.None,
                };

                if (!_state.TryBegin(out token))
                {
                    return SwapShowOutcome.Busy;
                }
                _ability = chosen;
                _cost = spCost > 0 ? spCost : 0;
                _modal = null;

                // Z-ORDER. forceOnTop only pushes the modal onto the VIEW-STATE stack
                // (GeoscapeView.cs:871-874 -> StateStack.SwitchToState); it assigns no canvas order, and
                // our panel is a last-sibling child of the ROOT canvas (PerkWikiPanel.cs:131-136), so it
                // would draw over the popup. Blank the wiki for the duration instead — a confirmation is
                // modal, the surface behind it must not be visible or clickable. The panel keeps its
                // hierarchy (CanvasGroup only), so scroll position and any open flyout survive a cancel.
                PerkWikiPanel.SetModalBlocked(true);

                geoView.OpenModal(ModalType.CharacterProgressionConfirmCharacter, res =>
                {
                    if (token != _state.Token)
                    {
                        return; // stale callback from an older request; it must not act on the new one
                    }
                    // The result usually arrives AFTER the hide (UIStateGeoModal.ExitState hides at :120
                    // and only then invokes _dialogHandler at :86), so the phase is already Idle and
                    // HidePatch has released. Resolve/release only if we got here first; the confirm
                    // entitlement is separate and order-independent.
                    if (_state.TryResolve(token))
                    {
                        Release();
                    }
                    if (res == ModalResult.Confirm && _state.TryClaimConfirm(token))
                    {
                        onConfirm();
                    }
                }, data, 100, forceOnTop: true, replaceTop: false);

                // OpenModal is synchronous (StateStack.cs:88 state.Enter -> UIStateGeoModal.EnterState:79
                // -> UIModuleModal.Show -> UIModal.Show -> ModalShowHandler), so a request still sitting in
                // Requested here never reached the screen. Resolve it now instead of leaving Pending stuck
                // forever with no captured UIModal for the self-heal to probe, and let the caller fall back.
                if (_state.Phase == SwapModalPhase.Requested && _state.TryResolve(token))
                {
                    Release();
                    return SwapShowOutcome.CannotShow;
                }
                opened = true;
                return SwapShowOutcome.Opened;
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] SwapConfirmModal.TryShow failed: " + ex.Message);
                return SwapShowOutcome.CannotShow;
            }
            finally
            {
                if (!opened)
                {
                    // Burn this request's confirm entitlement so a late callback cannot fire.
                    _state.TryClaimConfirm(token);
                    if (_state.TryResolve(token))
                    {
                        Release();
                    }
                }
            }
        }

        /// <summary>
        /// True when <paramref name="modal"/> is the popup we opened, i.e. its data carries the very def
        /// we are pending on. Reference identity, so another mod's confirm-buy popup is never touched.
        /// Gated on <see cref="SwapModalPhase.Requested"/>: only the ONE request still waiting for its
        /// show handler can be relabelled, so a later request's price can never land on an older popup.
        /// </summary>
        private static bool Owns(UIModal modal, out int cost)
        {
            cost = _cost;
            if (_state.Phase != SwapModalPhase.Requested || modal == null
                || !(modal.Data is ConfirmBuyAbilityDataBind.Data data))
            {
                return false;
            }
            return (object)data.Ability != null && ReferenceEquals(data.Ability, _ability);
        }

        private const string DrillStaminaWarningTerm = "ORACLE_DRILL_STAMINA_WARNING";
        private const string DrillStaminaWarningFallback = "Training a drill reduces the soldier's stamina to 0.";

        private struct ModalTextSnapshot
        {
            public Text Text;
            public Localize Localize;
            public Color Color;
            public string FallbackText;
        }

        private static ConfirmBuyAbilityDataBind _defaultsOwner;
        private static int _defaultDescFontSize;
        private static Color _defaultAbilityNameColor = Color.white;
        private static ModalTextSnapshot _defaultHeaderText;

        /// <summary>
        /// Snapshot the shared confirm modal's pristine vanilla styling once per binder instance BEFORE
        /// TFTV's <c>ConfirmBuyAbilityDataBind.ModalShowHandler</c> postfix can overwrite the header text,
        /// disable its <see cref="Localize"/>, tint ability name, or clamp description fontSize to 40.
        /// </summary>
        private static void CaptureVanillaDefaults(ConfirmBuyAbilityDataBind bind, UIModal modal)
        {
            if ((UnityEngine.Object)(object)bind == (UnityEngine.Object)null
                || (UnityEngine.Object)(object)modal == (UnityEngine.Object)null
                || (UnityEngine.Object)(object)_defaultsOwner == (UnityEngine.Object)(object)bind)
            {
                return;
            }
            _defaultsOwner = bind;
            _defaultDescFontSize = (UnityEngine.Object)(object)bind.AbilitiyDescriptionText != (UnityEngine.Object)null
                ? bind.AbilitiyDescriptionText.fontSize
                : 0;
            _defaultAbilityNameColor = (UnityEngine.Object)(object)bind.AbilityNameText != (UnityEngine.Object)null
                ? bind.AbilityNameText.color
                : Color.white;
            _defaultHeaderText = default;

            Text header = FindModalHeaderText(bind, modal);
            if ((UnityEngine.Object)(object)header != (UnityEngine.Object)null)
            {
                _defaultHeaderText = new ModalTextSnapshot
                {
                    Text = header,
                    Localize = header.GetComponent<Localize>(),
                    Color = header.color,
                    FallbackText = header.text,
                };
            }
        }

        /// <summary>
        /// Locate the single modal header <see cref="Text"/> that TFTV's
        /// <c>DrillsUI.ResolveConfirmationHeaderText</c> targets, while explicitly excluding button
        /// labels (<see cref="Selectable"/> / <see cref="PhoenixGeneralButton"/>), cost labels, and
        /// ability name/description fields.
        /// </summary>
        private static Text FindModalHeaderText(ConfirmBuyAbilityDataBind bind, UIModal modal)
        {
            Transform spCostParent = (UnityEngine.Object)(object)bind.SPCostText != (UnityEngine.Object)null
                ? bind.SPCostText.transform.parent
                : null;
            Text textMatchFallback = null;

            foreach (Text t in modal.GetComponentsInChildren<Text>(true))
            {
                if ((UnityEngine.Object)(object)t == (UnityEngine.Object)null
                    || (UnityEngine.Object)(object)t == (UnityEngine.Object)(object)bind.AbilityNameText
                    || (UnityEngine.Object)(object)t == (UnityEngine.Object)(object)bind.AbilitiyDescriptionText
                    || (UnityEngine.Object)(object)t == (UnityEngine.Object)(object)bind.SPCostText
                    || ((UnityEngine.Object)(object)spCostParent != (UnityEngine.Object)null
                        && t.transform.parent == spCostParent)
                    || (UnityEngine.Object)(object)t.GetComponentInParent<Selectable>() != (UnityEngine.Object)null
                    || (UnityEngine.Object)(object)t.GetComponentInParent<PhoenixGeneralButton>() != (UnityEngine.Object)null)
                {
                    continue;
                }

                Localize loc = t.GetComponent<Localize>();
                if (IsLikelyAbilityField(t.gameObject?.name, loc))
                {
                    continue;
                }
                if (IsHeaderObjectName(t.gameObject?.name) || MatchesHeaderLocalization(loc))
                {
                    return t;
                }
                if ((UnityEngine.Object)(object)textMatchFallback == (UnityEngine.Object)null
                    && IsConfirmationHeaderText(t.text))
                {
                    textMatchFallback = t;
                }
            }
            return textMatchFallback;
        }

        private static bool IsHeaderObjectName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            string lower = name.Replace(" ", string.Empty).ToLowerInvariant();
            return lower.Contains("header") || lower.Contains("title") || lower.Contains("question");
        }

        private static bool IsLikelyAbilityField(string name, Localize loc)
        {
            if (IsHeaderObjectName(name))
            {
                return false;
            }
            if (!string.IsNullOrEmpty(name))
            {
                string lower = name.Replace(" ", string.Empty).ToLowerInvariant();
                if (lower.Contains("abilityname") || lower.Contains("abilitydescription")
                    || lower.Contains("abilitydesc") || lower.Contains("skillname")
                    || lower.Contains("skilldescription") || lower.Contains("skilldesc"))
                {
                    return true;
                }
            }
            if ((UnityEngine.Object)(object)loc != (UnityEngine.Object)null && !string.IsNullOrEmpty(loc.Term))
            {
                string upper = loc.Term.ToUpperInvariant();
                if (upper.Contains("ABILITY_NAME") || upper.Contains("ABILITY_DESCRIPTION")
                    || upper.Contains("ABILITY_DESC") || upper.Contains("SKILL_DESCRIPTION")
                    || upper.Contains("SKILL_DESC"))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool MatchesHeaderLocalization(Localize loc)
        {
            if ((UnityEngine.Object)(object)loc == (UnityEngine.Object)null || string.IsNullOrEmpty(loc.Term))
            {
                return false;
            }
            string key = loc.Term;
            if (string.Equals(key, "UI_CHARACTERPROGRESSION_CONFIRM_ABILITY_TITLE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "CHARACTERPROGRESSION/CONFIRM_ABILITY_TITLE", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "UI/CHARACTERPROGRESSION/CONFIRMABILITY/TITLE", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            string upper = key.ToUpperInvariant();
            return upper.Contains("CONFIRM") && upper.Contains("ABILITY");
        }

        private static bool IsConfirmationHeaderText(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }
            string trimmed = value.Trim();
            return trimmed.Equals("ACQUIRE ABILITY", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("REPLACE ABILITY", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("ACQUIRE DRILL", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("REPLACE DRILL", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Re-label and restore OUR confirm popup AFTER both the vanilla binder and TFTV's drill modal
        /// postfix (<c>phoenixrising.tftv</c>) have run. Writes the exact swap SP cost FIRST so pricing is
        /// always accurate even if cosmetic restoration fails, then restores any styling TFTV mutated on
        /// the shared modal (header text/color + disabled <see cref="Localize"/>, ability name color,
        /// description fontSize and interpolated description) and appends the localized stamina warning
        /// when swapping to a drill under TFTV's stamina penalty option. Any other confirm-buy popup is
        /// left untouched.
        /// </summary>
        [HarmonyPatch(typeof(ConfirmBuyAbilityDataBind), "ModalShowHandler")]
        [HarmonyAfter("phoenixrising.tftv")]
        internal static class PriceLabelPatch
        {
            private static void Prefix(ConfirmBuyAbilityDataBind __instance, UIModal modal)
            {
                try
                {
                    CaptureVanillaDefaults(__instance, modal);
                }
                catch (Exception ex)
                {
                    OracleLog.Debug("[Oracle] SwapConfirmModal defaults capture failed: " + ex.Message);
                }
            }

            private static void Postfix(ConfirmBuyAbilityDataBind __instance, UIModal modal)
            {
                try
                {
                    if (!Owns(modal, out int cost))
                    {
                        return;
                    }
                    if (!_state.TryMarkShown(_state.Token))
                    {
                        return;
                    }
                    _modal = modal; // from here on Pending can verify the popup is still on screen

                    // Write exact swap SP cost FIRST so pricing is always updated even if anything
                    // cosmetic below throws.
                    Text label = __instance.SPCostText;
                    if ((UnityEngine.Object)(object)label != (UnityEngine.Object)null)
                    {
                        label.text = string.Format(__instance.SpTextPattern,
                            cost.ToString(CultureInfo.InvariantCulture));
                    }

                    // Restore ONLY the modal header text/color and re-enable its I2 Localize if TFTV disabled it.
                    ModalTextSnapshot snap = _defaultHeaderText;
                    if ((UnityEngine.Object)(object)snap.Text != (UnityEngine.Object)null)
                    {
                        snap.Text.color = snap.Color;
                        if ((UnityEngine.Object)(object)snap.Localize != (UnityEngine.Object)null)
                        {
                            snap.Localize.enabled = true;
                            snap.Localize.OnLocalize(true);
                        }
                        else if (!string.IsNullOrEmpty(snap.FallbackText))
                        {
                            snap.Text.text = snap.FallbackText;
                        }
                    }

                    if (modal.Data is ConfirmBuyAbilityDataBind.Data data
                        && (UnityEngine.Object)(object)data.Ability != (UnityEngine.Object)null
                        && (UnityEngine.Object)(object)data.Ability.ViewElementDef != (UnityEngine.Object)null)
                    {
                        if ((UnityEngine.Object)(object)__instance.AbilityNameText != (UnityEngine.Object)null)
                        {
                            __instance.AbilityNameText.color = _defaultAbilityNameColor;
                            __instance.AbilityNameText.text = data.Ability.ViewElementDef.DisplayName1.Localize();
                        }

                        if ((UnityEngine.Object)(object)__instance.AbilitiyDescriptionText != (UnityEngine.Object)null)
                        {
                            if (_defaultDescFontSize > 0)
                            {
                                __instance.AbilitiyDescriptionText.fontSize = _defaultDescFontSize;
                            }
                            // Interpolate against data.Ability (the chosen perk being previewed), matching
                            // GeoRosterAbilityDetailTooltip.cs:57 and FactionSoldierJoinDataBind.cs:45.
                            string desc = data.Ability.ViewElementDef.GetInterpolatedDescription(data.Ability);
                            if (TftvDrillsBridge.IsDrill(data.Ability) && TftvDrillsBridge.StaminaPenaltyEnabled)
                            {
                                string warning = Loc.Get(DrillStaminaWarningTerm, DrillStaminaWarningFallback);
                                if (!string.IsNullOrEmpty(warning))
                                {
                                    desc = string.IsNullOrEmpty(desc) ? warning : desc + "\n\n" + warning;
                                }
                            }
                            __instance.AbilitiyDescriptionText.text = desc;
                        }
                    }
                }
                catch (Exception ex)
                {
                    OracleLog.Debug("[Oracle] SwapConfirmModal price label failed: " + ex.Message);
                }
            }
        }

        /// <summary>
        /// The popup went away (UIModal.Hide, reached from UIStateGeoModal.ExitState:120 on EVERY exit
        /// path). Second, callback-independent resolve of the request.
        ///
        /// UIModal.Hide runs this twice per hide (the OnModalHide event at UIModal.cs:41 AND the
        /// IModalHandler loop at :42-45), and the dialog callback usually resolved the request already —
        /// so the resolve is token-gated and only accepts a popup we know reached the screen (Shown).
        /// Every repeat is then a no-op instead of clearing whatever came after.
        /// </summary>
        [HarmonyPatch(typeof(ConfirmBuyAbilityDataBind), "ModalHideHandler")]
        internal static class HidePatch
        {
            private static void Postfix()
            {
                if (_state.Phase == SwapModalPhase.Shown && _state.TryResolve(_state.Token))
                {
                    Release();
                }
            }
        }
    }
}
