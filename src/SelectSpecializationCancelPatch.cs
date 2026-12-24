using System;
using HarmonyLib;
using PhoenixPoint.Common.Utils;
using PhoenixPoint.Geoscape.View.ViewStates;
using UnityEngine;

namespace Morgott.Oracle
{
    /// <summary>
    /// Two-stage cancel for the dual-class subclass picker's "CLASS PERKS" wiki banner.
    ///
    /// Scoped strictly to <see cref="ModalType.DualClassPicker"/> and panels opened from the subclass
    /// picker (<see cref="PerkWikiPanel.OpenedFromSubclassPicker"/>), so other geoscape modals — notably
    /// <see cref="SwapConfirmModal"/> (<c>ModalType.CharacterProgressionConfirmCharacter</c>) — are never
    /// intercepted on Esc/RMB or allowed to close the swap wiki underneath on Cancel.
    /// </summary>
    [HarmonyPatch(typeof(UIStateGeoModal), "OnCancel")]
    internal static class UIStateGeoModalOnCancelPatch
    {
        private static bool Prefix(UIStateGeoModal __instance)
        {
            try
            {
                if (__instance != null
                    && __instance.ModalType == ModalType.DualClassPicker
                    && PerkWikiPanel.IsOpen
                    && PerkWikiPanel.OpenedFromSubclassPicker)
                {
                    PerkWikiPanel.Close();
                    return false; // swallow this cancel: keep the modal open, just close our banner
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] UIStateGeoModal.OnCancel prefix failed: " + ex.Message);
            }
            return true; // banner not open -> let the native cancel exit the modal as normal
        }
    }

    [HarmonyPatch(typeof(UIStateGeoModal), "ExitState")]
    internal static class UIStateGeoModalExitStatePatch
    {
        private static void Postfix(UIStateGeoModal __instance)
        {
            try
            {
                // Fail-safe: the subclass picker modal is closing for good -> never leave an orphan banner behind.
                if (__instance != null
                    && __instance.ModalType == ModalType.DualClassPicker
                    && PerkWikiPanel.IsOpen
                    && PerkWikiPanel.OpenedFromSubclassPicker)
                {
                    PerkWikiPanel.Close();
                }
            }
            catch (Exception ex)
            {
                OracleLog.Debug("[Oracle] UIStateGeoModal.ExitState postfix failed: " + ex.Message);
            }
        }
    }
}
