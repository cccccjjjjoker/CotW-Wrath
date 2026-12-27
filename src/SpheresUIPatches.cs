// Spheres of Power (魔域体系) Native ServiceWindows UGUI Page + Metamagic-style Workbench Modal.
// Built by cloning native WotR UGUI prefabs (ServiceWindowMenuPCView, FeatureSelectorView,
// CharGenFeatureSelectorItemPCView, SmartItemButton, SpellbookMixerSlotPCView, SpellbookBorderEntityView)
// so every panel, parchment sheet, button, scrollbar, input box, and card matches the base game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using HarmonyLib;
using Kingmaker;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UI;
using Kingmaker.UI.Common;
using Kingmaker.UI.Common.Animations;
using Kingmaker.UI.FullScreenUITypes;
using Kingmaker.UI.MVVM._PCView.CharGen.Phases.FeatureSelector;
using Kingmaker.UI.MVVM._PCView.ServiceWindows;
using Kingmaker.UI.MVVM._PCView.ServiceWindows.Menu;
using Kingmaker.UI.MVVM._PCView.ServiceWindows.Spellbook;
using Kingmaker.UI.MVVM._PCView.ServiceWindows.Spellbook.KnownSpells;
using Kingmaker.UI.MVVM._PCView.ServiceWindows.Spellbook.Metamagic;
using Kingmaker.UI.MVVM._VM.ServiceWindows;
using Kingmaker.UI.MVVM._VM.ServiceWindows.Menu;
using Kingmaker.UnitLogic;
using Owlcat.Runtime.UI.Controls.Button;
using Owlcat.Runtime.UI.Controls.Other;
using Owlcat.Runtime.UI.VirtualListSystem;
using TMPro;
using UniRx;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static class SpheresTemplateResolver
    {
        private static readonly FieldInfo SpellbookField = AccessTools.Field(typeof(ServiceWindowsPCView), "m_SpellbookPCView");
        private static readonly FieldInfo CharInfoField = AccessTools.Field(typeof(ServiceWindowsPCView), "m_CharacterInfoPCView");
        private static readonly FieldInfo BorderSpritesField = AccessTools.Field(typeof(SpellbookBorderEntityView), "m_Sprites");
        private static readonly FieldInfo MixerSlotField = AccessTools.Field(typeof(SpellbookMetamagicSelectorPCView), "m_MixerSlotView");
        private static readonly FieldInfo WriteSpellButtonField = AccessTools.Field(typeof(SpellbookMetamagicMixerPCView), "m_WriteSpellButton");
        private static readonly FieldInfo MetamagicButtonField = AccessTools.Field(typeof(SpellbookPCView), "m_MetamagicButton");
        private static readonly FieldInfo MetamagicContainerField = AccessTools.Field(typeof(SpellbookPCView), "m_MetamagicContainer");
        private static readonly FieldInfo KnownSpellsViewField = AccessTools.Field(typeof(SpellbookPCView), "m_KnownSpellsView");
        private static readonly FieldInfo KnownSpellItemField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._ConsoleView.ServiceWindows.Spellbook.SpellbookKnownSpellsView<SpellbookKnownSpellPCView, SpellbookSpellPCView>), "m_KnownSpellView");
        private static readonly FieldInfo KnownSpellBgField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._PCView.ServiceWindows.Spellbook.KnownSpells.SpellbookKnownSpellView), "m_BackgroundImage");
        private static readonly FieldInfo KnownSpellFrameField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._PCView.ServiceWindows.Spellbook.KnownSpells.SpellbookKnownSpellView), "m_StandardFrame");
        private static readonly FieldInfo KnownSpellLabelField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._PCView.ServiceWindows.Spellbook.KnownSpells.SpellbookKnownSpellView), "m_SpellNameLabel");
        private static readonly FieldInfo CharInfoAbilitiesField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.CharacterInfoPCView), "m_AbilitiesView");
        private static readonly FieldInfo CharInfoSkillsField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.CharacterInfoPCView), "m_SkillsBlockView");
        private static readonly FieldInfo SkillsLabelField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.Sections.Skills.CharInfoSkillsBlockView<Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.Sections.Skills.CharInfoSkillPCView>), "m_Label");
        private static readonly FieldInfo FeatureDisplayNameField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.Sections.Abilities.CharInfoFeatureView), "m_DisplayName");
        private static readonly FieldInfo FeatureSquareBorderField = AccessTools.Field(typeof(Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.Sections.Abilities.CharInfoFeatureView), "m_SquareBorder");

        private static bool IsCleanParchmentMaterial(Material mat)
        {
            if (mat == null) return false;
            string n = mat.name ?? "";
            return !n.Contains("Outline") && !n.Contains("Glow") && !n.Contains("Shadow") && !n.Contains("Underlay");
        }

        private static void TrySetBodyFont(NativeUiTemplates t, TextMeshProUGUI tmp)
        {
            if (tmp == null || tmp.font == null) return;
            if (t.BodyFont == null) t.BodyFont = tmp.font;
            if (t.BodyFontMaterial == null)
            {
                if (IsCleanParchmentMaterial(tmp.fontSharedMaterial))
                    t.BodyFontMaterial = tmp.fontSharedMaterial;
                else if (tmp.font.material != null)
                    t.BodyFontMaterial = tmp.font.material;
            }
        }

        internal static void PopulateFromScene(Transform windowsRoot, NativeUiTemplates t)
        {
            if (windowsRoot == null || t == null) return;

            var top = windowsRoot.Find("ServiceWindowMenuPCView/Top");
            if (t.MenuBarTemplate == null)
                t.MenuBarTemplate = windowsRoot.Find("ServiceWindowMenuPCView")?.gameObject;
            if (t.MenuButtonTemplate == null)
                t.MenuButtonTemplate = (top?.Find("Spellbook") ?? top?.Find("Map"))?.gameObject;
            if (t.CloseButtonTemplate == null)
                t.CloseButtonTemplate = top?.Find("Close")?.gameObject;
            if (t.CloseButtonSprite == null && t.CloseButtonTemplate != null)
            {
                var closeImg = t.CloseButtonTemplate.GetComponent<Image>()
                    ?? t.CloseButtonTemplate.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.sprite != null);
                t.CloseButtonSprite = closeImg?.sprite;
            }

            if (t.FramedButtonTemplate == null)
                t.FramedButtonTemplate = windowsRoot.Find("InventoryPCView/Inventory/SmartItemButton/FrameImage")?.gameObject;

            if (t.SelectedGlowTemplate == null)
                t.SelectedGlowTemplate = windowsRoot.Find("InventoryPCView/Inventory/Stash/StashContainer/PC_FilterBlock/FilterPCView/SwitchBar/All/Selected")?.gameObject;

            // 0. Extract native Metamagic Borders & Colors directly from BlueprintRoot.Instance.UIRoot.SpellBookColors
            var spellBookColors = BlueprintRoot.Instance?.UIRoot?.SpellBookColors;
            if (spellBookColors != null)
            {
                if (t.BorderSprites == null && spellBookColors.Borders != null && spellBookColors.Borders.Length > 0)
                    t.BorderSprites = spellBookColors.Borders;
                if (t.BorderColors == null && spellBookColors.Colors != null && spellBookColors.Colors.Length > 0)
                    t.BorderColors = spellBookColors.Colors;
            }

            // 0b. Extract opaque parchment background from ServiceWindowsPCView/Background
            if (t.ParchmentBgSprite == null && windowsRoot.parent != null)
            {
                var bgImg = windowsRoot.parent.GetComponentsInChildren<Image>(true)
                    .FirstOrDefault(i => i.sprite != null &&
                        (i.gameObject.name.Contains("Background") || i.gameObject.name.Contains("Parchment") || i.sprite.name.Contains("Parchment") || i.sprite.name.Contains("Book")) &&
                        !i.sprite.name.Contains("FrameIcon") && !i.sprite.name.Contains("IconSpell"));
                if (bgImg != null)
                    t.ParchmentBgSprite = bgImg.sprite;
            }

            var swPcView = windowsRoot.GetComponentInParent<ServiceWindowsPCView>();

            // 1. Extract from CharacterInfoPCView (always present inside ServiceWindowsPCView)
            var charInfoView = swPcView != null
                ? CharInfoField?.GetValue(swPcView) as Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.CharacterInfoPCView
                : windowsRoot.GetComponentInChildren<Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.CharacterInfoPCView>(true);
            if (charInfoView != null)
            {
                if (t.SubTabButtonTemplate == null)
                {
                    var menuEntity = charInfoView.GetComponentInChildren<Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.Menu.CharInfoMenuEntityView>(true);
                    if (menuEntity != null)
                        t.SubTabButtonTemplate = menuEntity.gameObject;
                }

                // Clean body font & material from CharInfoFeatureView / CharInfoSkillPCView
                var featureView = charInfoView.GetComponentInChildren<Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.Sections.Abilities.CharInfoFeatureView>(true);
                if (featureView != null)
                {
                    TrySetBodyFont(t, FeatureDisplayNameField?.GetValue(featureView) as TextMeshProUGUI);
                    if (t.CardBgSprite == null)
                    {
                        var fImg = featureView.GetComponent<Image>()
                            ?? featureView.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.sprite != null && (i.gameObject.name.Contains("Back") || i.gameObject.name.Contains("BG") || i.type == Image.Type.Sliced));
                        t.CardBgSprite = fImg?.sprite;
                    }
                    if (t.IconFrameSprite == null)
                        t.IconFrameSprite = (FeatureSquareBorderField?.GetValue(featureView) as Image)?.sprite;
                }

                if (t.BodyFont == null)
                {
                    var skillView = charInfoView.GetComponentInChildren<Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.Sections.Skills.CharInfoSkillView>(true);
                    if (skillView != null)
                        TrySetBodyFont(t, skillView.GetComponentInChildren<TextMeshProUGUI>(true));
                }

                // Native parchment ribbon section header (e.g. Skills / Abilities header)
                if (t.SectionHeaderSprite == null)
                {
                    var skillsBlock = CharInfoSkillsField?.GetValue(charInfoView) as MonoBehaviour;
                    var skillsLbl = skillsBlock != null ? SkillsLabelField?.GetValue(skillsBlock) as TextMeshProUGUI : null;
                    if (skillsLbl != null)
                    {
                        var hdrImg = skillsLbl.transform.parent?.GetComponent<Image>()
                            ?? skillsLbl.transform.parent?.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.sprite != null);
                        if (hdrImg != null && hdrImg.sprite != null)
                        {
                            t.SectionHeaderSprite = hdrImg.sprite;
                            t.SectionHeaderColor = hdrImg.color;
                        }
                    }
                }

                // Native ScrollRectExtended with WotR scrollbar
                if (t.ScrollRectTemplate == null)
                {
                    var abilitiesView = CharInfoAbilitiesField?.GetValue(charInfoView) as MonoBehaviour;
                    var sr = abilitiesView?.GetComponentInChildren<ScrollRectExtended>(true)
                        ?? charInfoView.GetComponentInChildren<ScrollRectExtended>(true);
                    if (sr != null)
                        t.ScrollRectTemplate = sr.gameObject;
                }
            }

            // 2. Extract from SpellbookPCView (always present inside ServiceWindowsPCView)
            var sbView = swPcView != null ? SpellbookField?.GetValue(swPcView) as SpellbookPCView : windowsRoot.GetComponentInChildren<SpellbookPCView>(true);
            if (sbView != null)
            {
                if (t.BorderSprites == null && BorderSpritesField != null)
                {
                    var borderView = sbView.GetComponentInChildren<SpellbookBorderEntityView>(true);
                    if (borderView != null)
                        t.BorderSprites = BorderSpritesField.GetValue(borderView) as Sprite[];
                }
                if (t.MixerSlotPrefab == null && MixerSlotField != null)
                {
                    var selector = sbView.GetComponentInChildren<SpellbookMetamagicSelectorPCView>(true);
                    if (selector != null)
                        t.MixerSlotPrefab = (MixerSlotField.GetValue(selector) as SpellbookMixerSlotPCView)?.gameObject;
                }

                // Prefer SpellbookMetamagicMixerPCView.m_WriteSpellButton for native metamagic button styling
                if (t.NativeButtonSprite == null && WriteSpellButtonField != null)
                {
                    var mixerView = sbView.GetComponentInChildren<SpellbookMetamagicMixerPCView>(true);
                    var writeBtn = mixerView != null ? WriteSpellButtonField.GetValue(mixerView) as OwlcatButton : null;
                    if (writeBtn != null)
                    {
                        var btnImg = writeBtn.GetComponent<Image>()
                            ?? writeBtn.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.sprite != null);
                        if (btnImg?.sprite != null && !(btnImg.sprite.name ?? "").Contains("HudLog"))
                        {
                            t.NativeButtonSprite = btnImg.sprite;
                            t.NativeButtonColor = btnImg.color;
                        }
                        var btnTmp = writeBtn.GetComponentInChildren<TextMeshProUGUI>(true);
                        if (btnTmp != null)
                        {
                            t.ButtonFont = btnTmp.font;
                            t.ButtonFontMaterial = IsCleanParchmentMaterial(btnTmp.fontSharedMaterial)
                                ? btnTmp.fontSharedMaterial
                                : btnTmp.font?.material;
                            t.NativeButtonTextColor = btnTmp.color;
                        }
                    }
                }

                if (t.NativeButtonSprite == null && MetamagicButtonField != null)
                {
                    var metaBtn = MetamagicButtonField.GetValue(sbView) as OwlcatButton;
                    if (metaBtn != null)
                    {
                        var btnImg = metaBtn.GetComponent<Image>()
                            ?? metaBtn.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.sprite != null);
                        if (btnImg?.sprite != null && !(btnImg.sprite.name ?? "").Contains("HudLog"))
                        {
                            t.NativeButtonSprite = btnImg.sprite;
                            t.NativeButtonColor = btnImg.color;
                        }
                        var btnTmp = metaBtn.GetComponentInChildren<TextMeshProUGUI>(true);
                        if (btnTmp != null)
                        {
                            if (t.ButtonFont == null) t.ButtonFont = btnTmp.font;
                            if (t.ButtonFontMaterial == null)
                                t.ButtonFontMaterial = IsCleanParchmentMaterial(btnTmp.fontSharedMaterial)
                                    ? btnTmp.fontSharedMaterial
                                    : btnTmp.font?.material;
                            if (t.NativeButtonSprite != null)
                                t.NativeButtonTextColor = btnTmp.color;
                        }
                    }
                }
                if (t.ModalWindowSprite == null && MetamagicContainerField != null)
                {
                    var metaContainer = MetamagicContainerField.GetValue(sbView) as FadeAnimator;
                    if (metaContainer != null)
                    {
                        var bgImg = metaContainer.GetComponent<Image>()
                            ?? metaContainer.GetComponentsInChildren<Image>(true).FirstOrDefault(i =>
                                i.sprite != null && i.type == Image.Type.Sliced &&
                                !i.sprite.name.Contains("FrameIcon") && !i.sprite.name.Contains("IconSpell"));
                        t.ModalWindowSprite = bgImg?.sprite;
                    }
                }
                if (KnownSpellsViewField != null && KnownSpellItemField != null)
                {
                    var knownView = KnownSpellsViewField.GetValue(sbView) as SpellbookKnownSpellsPCView;
                    var knownItem = knownView != null ? KnownSpellItemField.GetValue(knownView) as SpellbookKnownSpellPCView : null;
                    if (knownItem != null)
                    {
                        TrySetBodyFont(t, KnownSpellLabelField?.GetValue(knownItem) as TextMeshProUGUI);
                        if (t.CardBgSprite == null)
                            t.CardBgSprite = (KnownSpellBgField?.GetValue(knownItem) as Image)?.sprite;
                        if (t.IconFrameSprite == null)
                            t.IconFrameSprite = (KnownSpellFrameField?.GetValue(knownItem) as Image)?.sprite;
                    }
                }
                if (t.ScrollRectTemplate == null)
                {
                    var sr = sbView.GetComponentInChildren<ScrollRectExtended>(true);
                    if (sr != null)
                        t.ScrollRectTemplate = sr.gameObject;
                }
            }

            // 3. Extract WindowContainer from CharacterVisualSettingsAdvancedPCView (inside InventoryPCView)
            if (t.ModalWindowSprite == null)
            {
                var vsView = windowsRoot.GetComponentInChildren<Kingmaker.UI.MVVM._PCView.ServiceWindows.Inventory.VisualSettings.CharacterVisualSettingsAdvancedPCView>(true);
                var winTr = vsView?.transform.Find("WindowContainer");
                if (winTr != null)
                {
                    var winImg = winTr.GetComponent<Image>()
                        ?? winTr.GetComponentsInChildren<Image>(true).FirstOrDefault(i =>
                            i.sprite != null && i.type == Image.Type.Sliced &&
                            !i.sprite.name.Contains("FrameIcon") && !i.sprite.name.Contains("IconSpell"));
                    t.ModalWindowSprite = winImg?.sprite;
                }
            }

            // 4. Optional: Chargen FeatureSelectorView if present
            if (t.FeatureSelectorPrefab == null)
            {
                Transform fsTr =
                    Game.Instance?.UI?.Canvas?.transform.Find("ChargenPCView/ContentWrapper/DetailedViewZone/ChargenFeaturesDetailedPCView/FeatureSelectorPlace/FeatureSelectorView")
                    ?? Game.Instance?.UI?.GlobalMapCanvas?.transform.Find("ChargenPCView/ContentWrapper/DetailedViewZone/ChargenFeaturesDetailedPCView/FeatureSelectorPlace/FeatureSelectorView");

                if (fsTr != null)
                {
                    t.FeatureSelectorPrefab = fsTr.gameObject;
                    var selectorComp = fsTr.GetComponent<CharGenFeatureSelectorPCView>();
                    if (selectorComp != null && selectorComp.SlotPrefabs != null && selectorComp.SlotPrefabs.Count > 0)
                    {
                        t.FeatureCardPrefab = selectorComp.SlotPrefabs[0]?.gameObject;
                        if (t.FeatureCardPrefab != null)
                        {
                            if (t.CardBgSprite == null)
                            {
                                var cardImg = t.FeatureCardPrefab.GetComponent<Image>()
                                    ?? t.FeatureCardPrefab.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.sprite != null && i.gameObject.name.Contains("Back"));
                                t.CardBgSprite = cardImg?.sprite;
                            }
                            var cardTmp = t.FeatureCardPrefab.GetComponentInChildren<TextMeshProUGUI>(true);
                            TrySetBodyFont(t, cardTmp);
                        }
                    }

                    t.HeaderH2Prefab = fsTr.Find("HeaderH2")?.gameObject;
                    t.SearchInputPrefab = fsTr.Find("FeatureSearchView")?.gameObject
                        ?? fsTr.GetComponentInChildren<CharGenFeatureSearchPCView>(true)?.gameObject;
                }
            }

            // 5. Fallback for fonts (never use MenuButtonTemplate's glow/outline material for body text)
            if (t.BodyFont == null && t.MenuButtonTemplate != null)
            {
                var sampleTmp = t.MenuButtonTemplate.GetComponentInChildren<TextMeshProUGUI>(true);
                if (sampleTmp?.font != null)
                {
                    t.BodyFont = sampleTmp.font;
                    t.BodyFontMaterial = sampleTmp.font.material;
                }
            }
            if (t.BodyFont == null && TMP_Settings.defaultFontAsset != null)
            {
                t.BodyFont = TMP_Settings.defaultFontAsset;
                t.BodyFontMaterial = TMP_Settings.defaultFontAsset.material;
            }
            if (t.ButtonFont == null)
            {
                t.ButtonFont = t.BodyFont;
                t.ButtonFontMaterial = t.BodyFontMaterial;
            }

            LogDiagnostics(windowsRoot, t);
        }

        private static void LogDiagnostics(Transform windowsRoot, NativeUiTemplates t)
        {
            static string ObjName(UnityEngine.Object obj) => obj != null ? obj.name : "NULL";
            static string SpriteInfo(Sprite s) => s != null ? $"{s.name}(border={s.border})" : "NULL";

            string summary =
                $"[SpheresUI] TemplateDiag root={windowsRoot.name} | " +
                $"BodyFont={ObjName(t.BodyFont)}, BodyMat={ObjName(t.BodyFontMaterial)}(clean={IsCleanParchmentMaterial(t.BodyFontMaterial)}) | " +
                $"ButtonFont={ObjName(t.ButtonFont)}, ButtonMat={ObjName(t.ButtonFontMaterial)} | " +
                $"SubTab={ObjName(t.SubTabButtonTemplate)}, SectionHdr={SpriteInfo(t.SectionHeaderSprite)}, Scroll={ObjName(t.ScrollRectTemplate)} | " +
                $"BtnSprite={SpriteInfo(t.NativeButtonSprite)}, BtnColor={t.NativeButtonColor}, CloseSprite={SpriteInfo(t.CloseButtonSprite)} | " +
                $"CardBg={SpriteInfo(t.CardBgSprite)}, IconFrame={SpriteInfo(t.IconFrameSprite)}, ModalWin={SpriteInfo(t.ModalWindowSprite)}, ParchmentBg={SpriteInfo(t.ParchmentBgSprite)} | " +
                $"MixerSlot={ObjName(t.MixerSlotPrefab)}, Borders={(t.BorderSprites != null ? t.BorderSprites.Length.ToString() : "NULL")}, Colors={(t.BorderColors != null ? t.BorderColors.Length.ToString() : "NULL")} | " +
                $"FeatureSelector={ObjName(t.FeatureSelectorPrefab)}, FeatureCard={ObjName(t.FeatureCardPrefab)}, HeaderH2={ObjName(t.HeaderH2Prefab)}";

            if (summary == t.LastDiagSummary) return;
            t.LastDiagSummary = summary;
            SpheresUI.LogInfo(summary);
        }
    }

    // ---------- Native ServiceWindows Integration (VA2-style) ----------

    [HarmonyPatch(typeof(ServiceWindowsPCView))]
    internal static class SpheresServiceWindowsViewPatch
    {
        private static readonly FieldInfo MenuSelectorField = AccessTools.Field(typeof(ServiceWindowMenuPCView), "m_MenuSelector");
        private static readonly FieldInfo MenuEntitiesField = AccessTools.Field(typeof(ServiceWindowMenuSelectorPCView), "m_MenuEntities");
        private static readonly FieldInfo IsInitField = AccessTools.Field(typeof(ServiceWindowsPCView), "m_IsInit");
        private static readonly MethodInfo AddDisposableMethod = AccessTools.Method(typeof(ServiceWindowsPCView), "AddDisposable", new[] { typeof(IDisposable) });

        private static readonly ConditionalWeakTable<ServiceWindowsPCView, SpheresServicePagePCView> Pages =
            new ConditionalWeakTable<ServiceWindowsPCView, SpheresServicePagePCView>();

        [HarmonyPatch(nameof(ServiceWindowsPCView.Initialize))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        private static void InitializePostfix(ServiceWindowsPCView __instance)
        {
            try
            {
                if (__instance == null) return;
                if (Pages.TryGetValue(__instance, out _)) return;

                var top = __instance.transform.Find("Background/Windows/ServiceWindowMenuPCView/Top");
                var spellbook = top?.Find("Spellbook");
                var templateBtn = spellbook ?? top?.Find("Map");
                if (top == null || templateBtn == null) return;

                // Clone top menu entity button for "魔域" AFTER VA2 clones oldbar -> newselectionbar,
                // so VA2's secondary bar never inherits an orphaned Spheres button.
                if (top.Find("Spheres") == null)
                {
                    var cloneBtn = UnityEngine.Object.Instantiate(templateBtn.gameObject, top);
                    cloneBtn.name = "Spheres";
                    cloneBtn.transform.localScale = Vector3.one;

                    var vaBtn = top.Find("Map(Clone)");
                    cloneBtn.transform.SetSiblingIndex(SpheresUI.MenuInsertIndex(
                        spellbook?.GetSiblingIndex() ?? -1, vaBtn?.GetSiblingIndex() ?? -1, top.childCount - 1));

                    var closeTr = top.Find("Close");
                    if (closeTr != null) closeTr.SetAsLastSibling();

                    var labelTmp = cloneBtn.GetComponentInChildren<TextMeshProUGUI>(true);
                    if (labelTmp != null) labelTmp.text = "魔域";

                    var entityView = cloneBtn.GetComponent<ServiceWindowsMenuEntityPCView>();
                    var menuPcView = __instance.transform.Find("Background/Windows/ServiceWindowMenuPCView")?.GetComponent<ServiceWindowMenuPCView>();
                    var selector = menuPcView != null ? MenuSelectorField?.GetValue(menuPcView) as ServiceWindowMenuSelectorPCView : null;
                    var list = selector != null ? MenuEntitiesField?.GetValue(selector) as List<ServiceWindowsMenuEntityPCView> : null;
                    if (entityView != null && list != null && list.Count > 0 && !list.Contains(entityView))
                    {
                        int index = SpheresUI.MenuInsertIndex(
                            list.FindIndex(e => e != null && e.name == "Spellbook"),
                            list.FindIndex(e => e != null && e.name == "Map(Clone)"), list.Count);
                        list.Insert(index, entityView);
                    }

                    if (top is RectTransform topRt)
                        LayoutRebuilder.ForceRebuildLayoutImmediate(topRt);
                }

                var windowsRoot = __instance.transform.Find("Background/Windows");
                if (windowsRoot == null) return;

                var t = new NativeUiTemplates();
                SpheresTemplateResolver.PopulateFromScene(windowsRoot, t);

                var pageGo = new GameObject("CotW_SpheresServicePage", typeof(RectTransform));
                pageGo.transform.SetParent(windowsRoot, false);
                var page = pageGo.AddComponent<SpheresServicePagePCView>();
                page.Initialize(windowsRoot, t);
                Pages.Add(__instance, page);
                SpheresUI.ActivePageView = page;
            }
            catch (Exception ex)
            {
                SpheresUI.LogError("SpheresServiceWindowsViewPatch.Initialize failed: " + ex);
            }
        }

        [HarmonyPatch("BindViewImplementation")]
        [HarmonyPostfix]
        private static void BindPostfix(ServiceWindowsPCView __instance)
        {
            try
            {
                if (__instance == null || !Pages.TryGetValue(__instance, out var page)) return;
                SpheresUI.ActivePageView = page;

                var selectedUnitProp = Game.Instance?.SelectionCharacter?.SelectedUnit;
                if (selectedUnitProp != null)
                {
                    var disp = ObservableExtensions.Subscribe(selectedUnitProp, _ =>
                    {
                        if (page != null && page.gameObject.activeSelf)
                            page.Refresh();
                    });
                    AddDisposableMethod?.Invoke(__instance, new object[] { disp });
                }
            }
            catch (Exception ex)
            {
                SpheresUI.LogError("SpheresServiceWindowsViewPatch.Bind failed: " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(ServiceWindowsMenuVM), "CreateEntities")]
    internal static class SpheresMenuCreateEntitiesPatch
    {
        private static readonly FieldInfo EntitiesListField = AccessTools.Field(typeof(ServiceWindowsMenuVM), "m_EntitiesList");
        private static readonly MethodInfo AddDisposableMethod = AccessTools.Method(typeof(ServiceWindowsMenuVM), "AddDisposable", new[] { typeof(IDisposable) });

        [HarmonyPriority(Priority.First)]
        private static void Postfix(ServiceWindowsMenuVM __instance)
        {
            try
            {
                var list = EntitiesListField?.GetValue(__instance) as List<ServiceWindowsMenuEntityVM>;
                if (list == null) return;
                if (list.Any(e => e.ServiceWindowsType == SpheresUI.SpheresWindowType)) return;

                var entity = new ServiceWindowsMenuEntityVM(SpheresUI.SpheresWindowType);
                AddDisposableMethod?.Invoke(__instance, new object[] { entity });
                int index = SpheresUI.MenuInsertIndex(
                    list.FindIndex(e => e != null && e.ServiceWindowsType == ServiceWindowsType.Spellbook),
                    list.FindIndex(e => e != null && (int)e.ServiceWindowsType == 50), list.Count);
                list.Insert(index, entity);

                var prop = Game.Instance?.SelectionCharacter?.SelectedUnit;
                var unit = prop != null ? prop.Value.Value : null;
                entity.SetAvailable(unit?.Descriptor != null && SpheresRules.IsSpherecaster(unit.Descriptor));
            }
            catch (Exception ex)
            {
                SpheresUI.LogError("SpheresMenuCreateEntitiesPatch failed: " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(ServiceWindowsMenuVM), "OnUnitChanged")]
    internal static class SpheresMenuUnitChangedPatch
    {
        private static readonly FieldInfo EntitiesListField = AccessTools.Field(typeof(ServiceWindowsMenuVM), "m_EntitiesList");

        private static void Postfix(ServiceWindowsMenuVM __instance, UnitReference unitReference)
        {
            try
            {
                var list = EntitiesListField?.GetValue(__instance) as List<ServiceWindowsMenuEntityVM>;
                var entity = list?.FirstOrDefault(e => e.ServiceWindowsType == SpheresUI.SpheresWindowType);
                if (entity == null) return;
                var unit = unitReference.Value;
                entity.SetAvailable(unit?.Descriptor != null && SpheresRules.IsSpherecaster(unit.Descriptor));
            }
            catch (Exception ex)
            {
                SpheresUI.LogError("SpheresMenuUnitChangedPatch failed: " + ex);
            }
        }
    }

    [HarmonyPatch(typeof(UIUtility), nameof(UIUtility.GetServiceWindowsLabel))]
    internal static class SpheresServiceWindowsLabelPatch
    {
        private static void Postfix(ServiceWindowsType type, ref string __result)
        {
            if (type == SpheresUI.SpheresWindowType)
                __result = "魔域";
        }
    }

    [HarmonyPatch(typeof(ServiceWindowsVM))]
    internal static class SpheresServiceWindowsVMPatch
    {
        [HarmonyPatch(MethodType.Constructor)]
        [HarmonyPostfix]
        private static void CtorPostfix(ServiceWindowsVM __instance)
        {
            SpheresUI.ActiveServiceWindowsVM = __instance;
        }

        [HarmonyPatch("DisposeImplementation")]
        [HarmonyPostfix]
        private static void DisposePostfix(ServiceWindowsVM __instance)
        {
            if (ReferenceEquals(SpheresUI.ActiveServiceWindowsVM, __instance))
                SpheresUI.ActiveServiceWindowsVM = null;
        }

        [HarmonyPatch("ShowWindow")]
        [HarmonyPostfix]
        private static void ShowWindowPostfix(ServiceWindowsVM __instance, ServiceWindowsType type)
        {
            SpheresUI.ActiveServiceWindowsVM = __instance;
            if (type == SpheresUI.SpheresWindowType)
                SpheresUI.ActivePageView?.ShowAndRefresh();
        }

        [HarmonyPatch("HideWindow")]
        [HarmonyPostfix]
        private static void HideWindowPostfix(ServiceWindowsType type)
        {
            if (type == SpheresUI.SpheresWindowType)
                SpheresUI.ActivePageView?.HidePage();
        }

        [HarmonyPatch("GetFullScreenUIType")]
        [HarmonyPostfix]
        private static void GetFullScreenUITypePostfix(ServiceWindowsType type, ref FullScreenUIType __result)
        {
            if (type == SpheresUI.SpheresWindowType)
                __result = FullScreenUIType.SpellBook;
        }
    }

    // Native SpellbookPCView integration: keep quick jump button "魔域工作台 (<hotkey>)"
    [HarmonyPatch(typeof(SpellbookPCView))]
    internal static class SpheresSpellbookViewPatch
    {
        private static readonly FieldInfo MetamagicButtonField = AccessTools.Field(typeof(SpellbookPCView), "m_MetamagicButton");
        private static readonly PropertyInfo ViewModelProp = AccessTools.Property(typeof(SpellbookPCView), "ViewModel");
        private static readonly MethodInfo AddDisposableMethod = AccessTools.Method(typeof(SpellbookPCView), "AddDisposable", new[] { typeof(IDisposable) });
        private static readonly ConditionalWeakTable<SpellbookPCView, OwlcatButton> WorkbenchButtons =
            new ConditionalWeakTable<SpellbookPCView, OwlcatButton>();
        private static readonly List<OwlcatButton> TrackedButtons = new List<OwlcatButton>();

        internal static void RefreshAllLabels()
        {
            string text = $"魔域工作台 ({SpheresHotkeySettings.FormatHotkey()})";
            for (int i = TrackedButtons.Count - 1; i >= 0; i--)
            {
                var btn = TrackedButtons[i];
                if (btn == null)
                {
                    TrackedButtons.RemoveAt(i);
                    continue;
                }
                var label = btn.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null) label.text = text;
            }
        }

        [HarmonyPatch(nameof(SpellbookPCView.Initialize))]
        [HarmonyPostfix]
        private static void InitializePostfix(SpellbookPCView __instance)
        {
            try
            {
                if (__instance == null || MetamagicButtonField == null) return;
                if (WorkbenchButtons.TryGetValue(__instance, out _)) return;

                var template = MetamagicButtonField.GetValue(__instance) as OwlcatButton;
                if (template == null) return;

                var cloneGo = UnityEngine.Object.Instantiate(template.gameObject, __instance.transform);
                cloneGo.name = "CotW_SpheresWorkbenchButton";

                if (cloneGo.transform is RectTransform rt)
                {
                    rt.anchorMin = new Vector2(1f, 1f);
                    rt.anchorMax = new Vector2(1f, 1f);
                    rt.pivot = new Vector2(1f, 1f);
                    rt.anchoredPosition = new Vector2(-90f, -24f);
                }

                var label = cloneGo.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null) label.text = $"魔域工作台 ({SpheresHotkeySettings.FormatHotkey()})";

                var btn = cloneGo.GetComponent<OwlcatButton>();
                if (btn == null)
                {
                    UnityEngine.Object.Destroy(cloneGo);
                    return;
                }

                btn.OnLeftClick.RemoveAllListeners();
                ObservableExtensions.Subscribe(btn.OnLeftClickAsObservable(), _ => SpheresUI.Open());
                cloneGo.SetActive(false);
                WorkbenchButtons.Add(__instance, btn);
                TrackedButtons.Add(btn);
            }
            catch (Exception ex)
            {
                SpheresUI.LogError("SpheresSpellbookViewPatch.Initialize failed: " + ex);
            }
        }

        [HarmonyPatch("BindViewImplementation")]
        [HarmonyPostfix]
        private static void BindPostfix(SpellbookPCView __instance)
        {
            try
            {
                if (__instance == null || !WorkbenchButtons.TryGetValue(__instance, out var btn) || btn == null) return;
                var label = btn.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null) label.text = $"魔域工作台 ({SpheresHotkeySettings.FormatHotkey()})";
                var vmObj = ViewModelProp?.GetValue(__instance);
                var unitDescObj = vmObj?.GetType().GetProperty("UnitDescriptor")?.GetValue(vmObj) as IObservable<UnitDescriptor>;
                if (unitDescObj == null)
                {
                    btn.gameObject.SetActive(false);
                    return;
                }

                var disp = ObservableExtensions.Subscribe(unitDescObj, desc =>
                {
                    bool show = desc != null && SpheresRules.IsSpherecaster(desc);
                    btn.gameObject.SetActive(show);
                });
                AddDisposableMethod?.Invoke(__instance, new object[] { disp });
            }
            catch (Exception ex)
            {
                SpheresUI.LogError("SpheresSpellbookViewPatch.Bind failed: " + ex);
            }
        }
    }
}
