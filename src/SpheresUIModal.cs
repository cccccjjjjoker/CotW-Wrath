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
    internal sealed partial class SpheresServicePagePCView
    {
        // ---------- Metamagic-Style Customization Modal (Native WotR Window) ----------

        private void BuildModalShell()
        {
            modalOverlay = new GameObject("CotW_SpheresMetamagicOverlay", typeof(RectTransform), typeof(Image));
            modalOverlay.transform.SetParent(transform, false);
            var ovLe = modalOverlay.AddComponent<LayoutElement>();
            ovLe.ignoreLayout = true;

            var ovRt = modalOverlay.GetComponent<RectTransform>();
            ovRt.anchorMin = Vector2.zero;
            ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero;
            ovRt.offsetMax = Vector2.zero;
            modalOverlay.GetComponent<Image>().color = new Color(0.02f, 0.015f, 0.01f, 0.80f);

            modalWindowGo = new GameObject("CotW_SpheresMetamagicWindow", typeof(RectTransform), typeof(Image));
            modalWindowGo.transform.SetParent(modalOverlay.transform, false);
            var winImg = modalWindowGo.GetComponent<Image>();
            // Guaranteed opaque warm parchment base (never rely on potentially black/transparent external background sprites)
            winImg.color = new Color(0.86f, 0.80f, 0.68f, 1f);
            var winOutline = modalWindowGo.AddComponent<Outline>();
            winOutline.effectColor = new Color(0.30f, 0.20f, 0.09f, 1f);
            winOutline.effectDistance = new Vector2(2f, -2f);

            if (templates?.CardBgSprite != null)
            {
                var texGo = new GameObject("ParchmentTexture", typeof(RectTransform), typeof(Image));
                texGo.transform.SetParent(modalWindowGo.transform, false);
                var texRt = texGo.GetComponent<RectTransform>();
                texRt.anchorMin = Vector2.zero;
                texRt.anchorMax = Vector2.one;
                texRt.offsetMin = Vector2.zero;
                texRt.offsetMax = Vector2.zero;
                var texImg = texGo.GetComponent<Image>();
                texImg.sprite = templates.CardBgSprite;
                texImg.type = templates.CardBgSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                texImg.color = new Color(0.96f, 0.92f, 0.84f, 0.72f);
                texImg.raycastTarget = false;
            }

            var mRt = modalWindowGo.GetComponent<RectTransform>();
            mRt.anchorMin = new Vector2(0.11f, 0.145f);
            mRt.anchorMax = new Vector2(0.89f, 0.92f);
            mRt.offsetMin = Vector2.zero;
            mRt.offsetMax = Vector2.zero;

            // Header Bar (native parchment ribbon if available, else dark wood)
            var headerGo = new GameObject("ModalHeaderBar", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(modalWindowGo.transform, false);
            var hImg = headerGo.GetComponent<Image>();
            bool useLightHeader = templates?.SectionHeaderSprite != null;
            if (useLightHeader)
            {
                hImg.sprite = templates.SectionHeaderSprite;
                hImg.type = templates.SectionHeaderSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                hImg.color = templates.SectionHeaderColor;
            }
            else
            {
                hImg.color = new Color(0.18f, 0.13f, 0.085f, 0.98f);
                var hOutline = headerGo.AddComponent<Outline>();
                hOutline.effectColor = new Color(0.55f, 0.42f, 0.21f, 0.90f);
                hOutline.effectDistance = new Vector2(1f, -1f);
            }
            var hRt = headerGo.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = new Vector2(0f, -10f);
            hRt.sizeDelta = new Vector2(-24f, 42f);

            modalHeaderLabel = CreateText("Label", headerGo.transform, "魔域超魔自定义", 18,
                useLightHeader ? InkPrimary : LightGold, FontStyles.Bold);
            modalHeaderLabel.alignment = TextAlignmentOptions.MidlineLeft;
            modalHeaderLabel.enableAutoSizing = false;
            var hlRt = modalHeaderLabel.rectTransform;
            hlRt.anchorMin = Vector2.zero;
            hlRt.anchorMax = Vector2.one;
            hlRt.offsetMin = new Vector2(16f, 0f);
            hlRt.offsetMax = new Vector2(-50f, 0f);

            GameObject closeBtn;
            if (templates?.CloseButtonSprite != null)
            {
                closeBtn = new GameObject("CloseButton", typeof(RectTransform), typeof(Image));
                closeBtn.transform.SetParent(headerGo.transform, false);
                var cbImg = closeBtn.GetComponent<Image>();
                cbImg.sprite = templates.CloseButtonSprite;
                cbImg.preserveAspect = true;
                var ob = closeBtn.AddComponent<OwlcatButton>();
                ob.Interactable = true;
                ob.OnLeftClick.AddListener(CloseModal);
            }
            else
            {
                closeBtn = CreateNativeButton(headerGo.transform, "×", CloseModal, width: 34f, height: 32f);
            }
            var cRt = closeBtn.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(1f, 0.5f);
            cRt.anchorMax = new Vector2(1f, 0.5f);
            cRt.pivot = new Vector2(1f, 0.5f);
            cRt.anchoredPosition = new Vector2(-6f, 0f);
            cRt.sizeDelta = new Vector2(34f, 34f);

            // ScrollRect Body (between header and pinned footer)
            var scrollGo = BuildScrollableContainer(modalWindowGo.transform, "ModalScroll", out var vpRt, out modalBodyRoot, out modalScrollRectExt, out modalScrollRect);
            var sRt = scrollGo.GetComponent<RectTransform>();
            sRt.anchorMin = Vector2.zero;
            sRt.anchorMax = Vector2.one;
            sRt.offsetMin = new Vector2(16f, 68f);
            sRt.offsetMax = new Vector2(-16f, -60f);
            ConfigureScrollView(scrollGo, vpRt, modalBodyRoot, modalScrollRectExt, modalScrollRect, new RectOffset(8, 12, 6, 12));

            // Pinned Modal Footer Bar
            var footerGo = new GameObject("ModalFooterBar", typeof(RectTransform), typeof(Image));
            footerGo.transform.SetParent(modalWindowGo.transform, false);
            var fImg = footerGo.GetComponent<Image>();
            fImg.color = new Color(0.76f, 0.68f, 0.54f, 0.45f);
            var fRt = footerGo.GetComponent<RectTransform>();
            fRt.anchorMin = new Vector2(0f, 0f);
            fRt.anchorMax = new Vector2(1f, 0f);
            fRt.pivot = new Vector2(0.5f, 0f);
            fRt.anchoredPosition = new Vector2(0f, 10f);
            fRt.sizeDelta = new Vector2(-32f, 48f);

            var fHlg = footerGo.AddComponent<HorizontalLayoutGroup>();
            fHlg.padding = new RectOffset(10, 10, 4, 4);
            fHlg.spacing = 10f;
            fHlg.childAlignment = TextAnchor.MiddleLeft;
            fHlg.childControlWidth = true;
            fHlg.childControlHeight = true;
            fHlg.childForceExpandWidth = false;
            fHlg.childForceExpandHeight = true;
            modalFooterRoot = fRt;

            modalOverlay.SetActive(false);
        }

        private void OpenModal(UnitEntityData unit, ISphereWorkbenchProvider provider, RegisteredSphereSpell editingEntry)
        {
            modalProvider = provider;
            modalEditingEntry = editingEntry;
            modalExplicitSlots.Clear();
            modalExpandedGroupId = null;
            modalDetailTitle = provider.DisplayName;
            modalDetailDesc = "点击或悬停上方任意天赋卡片，此处将显示完整规则原文。";
            modalDetailIcon = null;
            if (editingEntry != null)
            {
                modalRecipe = editingEntry.GetEffectiveRecipe().Clone();
                modalDraftName = editingEntry.CustomName;
                modalDraftCircle = editingEntry.Circle;
                string defTmpl = provider.CreateDefaultRecipe().TemplateKey;
                if (modalRecipe.TemplateKey != defTmpl)
                    modalExplicitSlots.Add("Template");
                foreach (var grp in provider.GetChoiceGroups(unit.Descriptor, modalRecipe))
                {
                    string val = modalRecipe.GetSelection(grp.GroupId, "");
                    if (!string.IsNullOrEmpty(val) && !(grp.GroupId == "BlastType1" && val == "Bludgeoning"))
                        modalExplicitSlots.Add("Group:" + grp.GroupId);
                }
            }
            else
            {
                modalRecipe = provider.CreateDefaultRecipe();
                modalDraftName = $"自定义{provider.DisplayName}";
                modalDraftCircle = 1;
            }
            provider.NormalizeRecipe(unit.Descriptor, modalRecipe);
            SyncSlotsFromRecipe(unit.Descriptor);
            modalOpen = true;
            modalOverlay.transform.SetAsLastSibling();
            modalOverlay.SetActive(true);
            RefreshModalContent(unit);
            ForceRebuild(resetScroll: true);
        }

        private void CloseModal()
        {
            modalOpen = false;
            modalEditingEntry = null;
            if (modalOverlay != null) modalOverlay.SetActive(false);
        }

        private void SyncSlotsFromRecipe(UnitDescriptor desc)
        {
            for (int i = 0; i < modalSlots.Length; i++) modalSlots[i] = null;
            if (modalProvider == null || modalRecipe == null) return;

            int idx = 0;
            var templatesList = modalProvider.GetTemplates(desc);
            var curTmpl = templatesList.FirstOrDefault(t => t.Key == modalRecipe.TemplateKey);
            string defTmplKey = modalProvider.CreateDefaultRecipe().TemplateKey;
            if (curTmpl != null && idx < modalSlots.Length && (modalExplicitSlots.Contains("Template") || curTmpl.Key != defTmplKey))
            {
                modalSlots[idx++] = new SphereModalSlotEntry
                {
                    Category = "Template",
                    ValueId = curTmpl.Key,
                    Title = curTmpl.Label,
                    Subtitle = "形态模板"
                };
            }

            var groups = modalProvider.GetChoiceGroups(desc, modalRecipe);
            foreach (var grp in groups)
            {
                string val = modalRecipe.GetSelection(grp.GroupId, "");
                if (string.IsNullOrEmpty(val)) continue;
                bool isDefaultBludgeon = grp.GroupId == "BlastType1" && val == "Bludgeoning";
                if (isDefaultBludgeon && !modalExplicitSlots.Contains("Group:" + grp.GroupId))
                    continue;
                var item = grp.Items.FirstOrDefault(x => x.Id == val);
                if (item != null && idx < modalSlots.Length)
                {
                    modalSlots[idx++] = new SphereModalSlotEntry
                    {
                        Category = "Group:" + grp.GroupId,
                        ValueId = item.Id,
                        Title = item.Label,
                        Subtitle = grp.Title
                    };
                }
            }

            var toggles = modalProvider.GetToggleOptions(desc, modalRecipe);
            foreach (var tog in toggles)
            {
                if (tog.ExtraSpCost < 0 && modalRecipe.HasFlag(tog.Id) && idx < modalSlots.Length)
                {
                    modalSlots[idx++] = new SphereModalSlotEntry
                    {
                        Category = "Flag:" + tog.Id,
                        ValueId = tog.Id,
                        Title = tog.Label,
                        Subtitle = "天赋修饰"
                    };
                }
            }
        }

        private void ApplySlotTalent(UnitEntityData unit, int targetSlot, SphereTalentDragItem item)
        {
            if (item == null) return;
            ApplySlotTalent(unit, targetSlot, item.Category, item.ValueId);
        }

        private void ApplySlotTalent(UnitEntityData unit, int targetSlot, string category, string valueId)
        {
            if (unit?.Descriptor == null || modalProvider == null || modalRecipe == null || string.IsNullOrEmpty(category)) return;
            var desc = unit.Descriptor;

            for (int i = 0; i < modalSlots.Length; i++)
            {
                if (modalSlots[i] == null) continue;
                if (modalSlots[i].Category == category ||
                    (modalSlots[i].Category == category && modalSlots[i].ValueId == valueId))
                {
                    modalSlots[i] = null;
                }
            }

            if (category == "Template")
            {
                modalExplicitSlots.Add("Template");
                modalRecipe.TemplateKey = valueId;
            }
            else if (category.StartsWith("Group:", StringComparison.Ordinal))
            {
                modalExplicitSlots.Add(category);
                modalRecipe.SetSelection(category.Substring(6), valueId);
            }
            else if (category.StartsWith("Flag:", StringComparison.Ordinal))
                modalRecipe.SetFlag(valueId, true);

            modalProvider.NormalizeRecipe(desc, modalRecipe);
            SyncSlotsFromRecipe(desc);
            RefreshModalContent(unit);
        }

        private void RemoveSlotTalent(UnitEntityData unit, int slotIndex)
        {
            if (unit?.Descriptor == null || modalProvider == null || modalRecipe == null) return;
            if (slotIndex < 0 || slotIndex >= modalSlots.Length) return;
            var entry = modalSlots[slotIndex];
            if (entry == null) return;

            if (entry.Category == "Template")
            {
                modalExplicitSlots.Remove("Template");
                modalRecipe.TemplateKey = modalProvider.CreateDefaultRecipe().TemplateKey;
            }
            else if (entry.Category.StartsWith("Group:", StringComparison.Ordinal))
            {
                modalExplicitSlots.Remove(entry.Category);
                string gid = entry.Category.Substring(6);
                modalRecipe.SetSelection(gid, gid == "BlastType1" ? "Bludgeoning" : "");
            }
            else if (entry.Category.StartsWith("Flag:", StringComparison.Ordinal))
                modalRecipe.SetFlag(entry.ValueId, false);

            modalProvider.NormalizeRecipe(unit.Descriptor, modalRecipe);
            SyncSlotsFromRecipe(unit.Descriptor);
            RefreshModalContent(unit);
        }

        private void RefreshModalContent(UnitEntityData unit)
        {
            if (modalBodyRoot == null || modalProvider == null || modalRecipe == null) return;
            ClearChildren(modalBodyRoot);
            modalNameInput = null;
            modalDetailTitleTmp = null;
            modalDetailDescTmp = null;
            modalDetailIconImg = null;

            var desc = unit.Descriptor;
            var rootCanvas = GetComponentInParent<Canvas>();

            if (modalHeaderLabel != null)
                modalHeaderLabel.text = $"{modalProvider.DisplayName} — 魔域超魔自定义";

            // 1. Topmost: Custom Name + Circle (0..10)
            var nameRow = CreateRow(modalBodyRoot, 44f, 8f);
            var nLbl = CreateText("NameLbl", nameRow.transform, "法术名称：", 15, InkAccent, FontStyles.Bold);
            AddLayoutElement(nLbl.gameObject, minW: 80f, prefW: 82f);
            modalNameInput = CreateNativeInputField(nameRow.transform, modalDraftName ?? "", val => modalDraftName = val);
            AddLayoutElement(modalNameInput.gameObject, minW: 180f, flexW: 1f, minH: 36f, prefH: 36f);

            var cLbl = CreateText("CircleLbl", nameRow.transform, "环位：", 15, InkAccent, FontStyles.Bold);
            AddLayoutElement(cLbl.gameObject, minW: 48f, prefW: 50f);
            CreateNativeButton(nameRow.transform, "-", () =>
            {
                if (modalDraftCircle > 0) { modalDraftCircle--; RefreshModalContent(unit); }
            }, width: 40f, height: 34f, interactable: modalDraftCircle > 0);
            var cVal = CreateText("CircleVal", nameRow.transform, $"{modalDraftCircle} 环", 15, InkAccent, FontStyles.Bold);
            cVal.alignment = TextAlignmentOptions.Center;
            AddLayoutElement(cVal.gameObject, minW: 52f, prefW: 56f);
            CreateNativeButton(nameRow.transform, "+", () =>
            {
                if (modalDraftCircle < 10) { modalDraftCircle++; RefreshModalContent(unit); }
            }, width: 40f, height: 34f, interactable: modalDraftCircle < 10);

            // 2. Upper: Available Talent Bars (compact 2-column cards, grouped two-level selection)
            AddModalSectionHeader("可用魔域天赋（点击展开或填入，拖动可放入槽位；悬停查看原文）");

            var talentBars = CollectAvailableTalentBars(desc);
            TalentBarDesc expandedBar = null;
            for (int i = 0; i < talentBars.Count; i += 2)
            {
                var pairRow = CreateAutoRow(modalBodyRoot, 10f);
                for (int j = 0; j < 2; j++)
                {
                    if (i + j < talentBars.Count)
                    {
                        var capturedBar = talentBars[i + j];
                        bool isUsed = capturedBar.SubItems != null && capturedBar.SubItems.Count > 0
                            ? capturedBar.SubItems.Any(sub => modalSlots.Any(s => s != null && s.Category == capturedBar.Category && s.ValueId == sub.Id))
                            : modalSlots.Any(s => s != null && s.Category == capturedBar.Category && s.ValueId == capturedBar.ValueId);
                        bool isExpanded = !string.IsNullOrEmpty(capturedBar.ExpandKey) && modalExpandedGroupId == capturedBar.ExpandKey;
                        if (isExpanded) expandedBar = capturedBar;

                        string badge = capturedBar.SubItems != null && capturedBar.SubItems.Count > 1
                            ? (isExpanded ? "  ▾" : $"  ▸ ({capturedBar.SubItems.Count})")
                            : "";
                        Sprite cardIcon = capturedBar.Icon ?? modalProvider.GetOptionIcon(capturedBar.Category, capturedBar.ValueId) ?? modalProvider.GetIcon(modalRecipe);

                        var barGo = CreateNativeCardItem(pairRow.transform, capturedBar.Title + badge, "",
                            cardIcon, null, isUsed ? modalRecipe.BorderIndex : 0, isUsed || isExpanded, compact: true,
                            borderColorIndex: modalRecipe.BorderColorIndex);
                        AddLayoutElement(barGo, flexW: 1f);

                        var hoverComp = barGo.AddComponent<SphereTalentHoverPreview>();
                        hoverComp.OnHover = () => SetModalDetailLive(capturedBar.Title, capturedBar.Desc, cardIcon);

                        if (capturedBar.SubItems != null && capturedBar.SubItems.Count > 1)
                        {
                            var btn = barGo.AddComponent<OwlcatButton>();
                            btn.Interactable = true;
                            btn.OnLeftClick.AddListener(() =>
                            {
                                modalDetailTitle = capturedBar.Title;
                                modalDetailDesc = capturedBar.Desc;
                                modalDetailIcon = cardIcon;
                                modalExpandedGroupId = isExpanded ? null : capturedBar.ExpandKey;
                                RefreshModalContent(unit);
                            });
                        }
                        else
                        {
                            var dragComp = barGo.AddComponent<SphereTalentDragItem>();
                            dragComp.Category = capturedBar.Category;
                            dragComp.ValueId = capturedBar.ValueId;
                            dragComp.DisplayTitle = capturedBar.Title;
                            dragComp.RootCanvas = rootCanvas;
                            dragComp.OnQuickClick = item =>
                            {
                                modalDetailTitle = capturedBar.Title;
                                modalDetailDesc = capturedBar.Desc;
                                modalDetailIcon = cardIcon;
                                int emptyIdx = Array.FindIndex(modalSlots, s => s == null);
                                if (emptyIdx < 0) emptyIdx = 0;
                                ApplySlotTalent(unit, emptyIdx, item);
                            };
                        }
                    }
                    else
                    {
                        var emptyCol = new GameObject("SpacerCol", typeof(RectTransform));
                        emptyCol.transform.SetParent(pairRow.transform, false);
                        AddLayoutElement(emptyCol, flexW: 1f, minH: 1f);
                    }
                }
            }

            // 2b. Sub-option list for expanded grouped talent (2-column cards with icon + name, matching main options)
            if (expandedBar?.SubItems != null && expandedBar.SubItems.Count > 1)
            {
                AddModalSectionHeader($"选择「{expandedBar.Title}」具体子选项（点击填入，悬停查看原文）");
                var subs = expandedBar.SubItems;
                for (int i = 0; i < subs.Count; i += 2)
                {
                    var subRow = CreateAutoRow(modalBodyRoot, 10f);
                    for (int j = 0; j < 2; j++)
                    {
                        if (i + j < subs.Count)
                        {
                            var sub = subs[i + j];
                            bool subSelected = modalSlots.Any(s => s != null && s.Category == expandedBar.Category && s.ValueId == sub.Id);
                            string costTag = sub.ExtraSpCost > 0 ? $" (+{sub.ExtraSpCost} SP)" : "";
                            string subTitle = (!string.IsNullOrEmpty(sub.SubLabel) ? sub.SubLabel : sub.Label) + costTag;
                            var capturedCat = expandedBar.Category;
                            var capturedSub = sub;
                            var subIcon = sub.Icon ?? modalProvider.GetOptionIcon(capturedCat, sub.Id) ?? expandedBar.Icon ?? modalProvider.GetIcon(modalRecipe);

                            var subCard = CreateNativeCardItem(subRow.transform, subTitle, "",
                                subIcon, () =>
                                {
                                    modalDetailTitle = capturedSub.Label;
                                    modalDetailDesc = capturedSub.Description;
                                    modalDetailIcon = subIcon;
                                    int emptyIdx = Array.FindIndex(modalSlots, s => s == null);
                                    if (emptyIdx < 0) emptyIdx = 0;
                                    ApplySlotTalent(unit, emptyIdx, capturedCat, capturedSub.Id);
                                }, subSelected ? modalRecipe.BorderIndex : 0, subSelected, compact: true,
                                borderColorIndex: modalRecipe.BorderColorIndex);
                            AddLayoutElement(subCard, flexW: 1f);

                            var subHover = subCard.AddComponent<SphereTalentHoverPreview>();
                            subHover.OnHover = () => SetModalDetailLive(capturedSub.Label, capturedSub.Description, subIcon);
                        }
                        else
                        {
                            var emptyCol = new GameObject("SubSpacerCol", typeof(RectTransform));
                            emptyCol.transform.SetParent(subRow.transform, false);
                            AddLayoutElement(emptyCol, flexW: 1f, minH: 1f);
                        }
                    }
                }
            }

            // 2c. Dedicated full original-text detail panel
            {
                Sprite detailIcon = modalDetailIcon ?? modalProvider.GetIcon(modalRecipe);
                string detailTitle = string.IsNullOrEmpty(modalDetailTitle) ? modalProvider.DisplayName : modalDetailTitle;
                string detailBody = string.IsNullOrEmpty(modalDetailDesc) ? "点击或悬停上方任意天赋卡片，此处将显示完整规则原文。" : modalDetailDesc;
                var detailCard = CreateNativeCardItem(modalBodyRoot, detailTitle, detailBody, detailIcon, null, 0, false, compact: false);
                modalDetailTitleTmp = detailCard.transform.Find("TextColumn/Title")?.GetComponent<TextMeshProUGUI>();
                modalDetailDescTmp = detailCard.transform.Find("TextColumn/Description")?.GetComponent<TextMeshProUGUI>();
                modalDetailIconImg = detailCard.transform.Find("IconPlace/Icon")?.GetComponent<Image>();
            }

            // 3. Middle: Center Native Mixer Slot surrounded by 10 talent slots (5 left, center icon, 5 right)
            string slotHint = modalProvider.GetSlotHintText(desc, modalRecipe);
            AddModalSectionHeader(string.IsNullOrEmpty(slotHint) ? "能力定制槽位（拖入或点击天赋填入；点击已填入槽位移除）" : slotHint);

            var ringRow = CreateAutoRow(modalBodyRoot, 14f);
            var leftCol = CreateSlotColumn(ringRow.transform, "LeftSlots", new[] { 0, 1, 2, 3, 4 }, unit);
            AddLayoutElement(leftCol, flexW: 1f);

            var centerCol = new GameObject("CenterAbilityCol", typeof(RectTransform));
            centerCol.transform.SetParent(ringRow.transform, false);
            var centerVlg = centerCol.AddComponent<VerticalLayoutGroup>();
            centerVlg.spacing = 6f;
            centerVlg.childAlignment = TextAnchor.MiddleCenter;
            centerVlg.childControlWidth = false;
            centerVlg.childControlHeight = false;
            AddLayoutElement(centerCol, minW: 116f, prefW: 116f);
            CreateAbilitySlotPreview(centerCol.transform, modalProvider.GetIcon(modalRecipe), modalRecipe.BorderIndex, 84f, modalRecipe.BorderColorIndex);
            var centerName = CreateText("CenterName", centerCol.transform, modalProvider.DisplayName, 14, InkAccent, FontStyles.Bold);
            centerName.alignment = TextAlignmentOptions.Center;

            var rightCol = CreateSlotColumn(ringRow.transform, "RightSlots", new[] { 5, 6, 7, 8, 9 }, unit);
            AddLayoutElement(rightCol, flexW: 1f);

            // 4. Lower: Extra SP Enhancement Toggles + Live Preview
            AddModalSectionHeader("能力自带强化选项（额外消耗魔力点）");
            var toggles = modalProvider.GetToggleOptions(desc, modalRecipe);
            foreach (var tog in toggles)
            {
                if (tog.ExtraSpCost < 0) continue; // GatherEnergy is in talent bar pool
                string flagId = tog.Id;
                bool on = modalRecipe.HasFlag(flagId);
                var card = AddNativeCardItemTo(modalBodyRoot, tog.Label,
                    string.IsNullOrEmpty(tog.Description) ? "额外消耗魔力点强化本次能力" : tog.Description,
                    null, null, 0, on);
                CreateNativeButton(card.ActionParent, on ? "已开启" : "开启", () =>
                {
                    modalRecipe.SetFlag(flagId, !on);
                    modalProvider.NormalizeRecipe(desc, modalRecipe);
                    SyncSlotsFromRecipe(desc);
                    RefreshModalContent(unit);
                }, width: 88f, height: 32f, selected: on);
            }

            // 4b. Metamagic Feats (apply owned metamagic feats directly to this custom sphere spell)
            var ownedMetamagics = SpheresRules.CollectOwnedMetamagicFeats(desc);
            if (ownedMetamagics.Count > 0)
            {
                AddModalSectionHeader("超魔专长（点击开关，按魔力点支付额外消耗）");
                for (int i = 0; i < ownedMetamagics.Count; i += 2)
                {
                    var metaRow = CreateAutoRow(modalBodyRoot, 10f);
                    for (int j = 0; j < 2; j++)
                    {
                        if (i + j < ownedMetamagics.Count)
                        {
                            var mm = ownedMetamagics[i + j];
                            bool mmOn = modalRecipe.HasMetamagic(mm.Flag);
                            string costTag = mm.ExtraSp > 0 ? $" (+{mm.ExtraSp} SP)" : " (+0 SP)";
                            var capturedFlag = mm.Flag;
                            var capturedOn = mmOn;
                            var mmCard = CreateNativeCardItem(metaRow.transform, $"{mm.Name}{costTag}",
                                capturedOn ? "已启用" : "未启用",
                                mm.Icon, () =>
                                {
                                    modalRecipe.SetMetamagic(capturedFlag, !capturedOn);
                                    RefreshModalContent(unit);
                                }, 0, capturedOn, compact: true);
                            AddLayoutElement(mmCard, flexW: 1f);
                        }
                        else
                        {
                            var emptyCol = new GameObject("MetaSpacerCol", typeof(RectTransform));
                            emptyCol.transform.SetParent(metaRow.transform, false);
                            AddLayoutElement(emptyCol, flexW: 1f, minH: 1f);
                        }
                    }
                }
            }

            string previewText = modalProvider.DescribeRecipe(desc, modalRecipe);
            if (modalRecipe.MetamagicMask != 0)
            {
                int mmSp = SpheresRules.CalculateMetamagicMaskExtraSp(desc, modalRecipe.MetamagicMask);
                string mmList = SpheresRules.FormatMetamagicMask(modalRecipe.MetamagicMask);
                previewText += $"\n• 超魔：{mmList}\n• 超魔额外消耗：+{mmSp} SP";
            }

            AddNativeCardItemTo(modalBodyRoot, "实时效果与消耗预览",
                previewText,
                modalProvider.GetIcon(modalRecipe), null, modalRecipe.BorderIndex, false, modalRecipe.BorderColorIndex);

            // 5. Bottom: Metamagic-style Icon Border Style & Color Selector (UIRoot.SpellBookColors)
            AddModalSectionHeader("图标边框样式与颜色（原版超魔边框）");
            var borderRow = CreateRow(modalBodyRoot, 52f, 8f);
            int spriteCount = templates?.BorderSprites != null ? templates.BorderSprites.Length : 0;
            int borderCount = spriteCount > 0 ? Math.Min(9, spriteCount + 1) : 6;
            for (int bIdx = 0; bIdx < borderCount; bIdx++)
            {
                int capturedIdx = bIdx;
                bool isSel = modalRecipe.BorderIndex == capturedIdx;
                var borderBtn = CreateNativeButton(borderRow.transform, capturedIdx == 0 ? "默认" : $"样式{capturedIdx}", () =>
                {
                    modalRecipe.BorderIndex = capturedIdx;
                    RefreshModalContent(unit);
                }, width: 88f, height: 40f, selected: isSel);

                var previewSprite = GetBorderSprite(capturedIdx);
                if (previewSprite != null)
                {
                    var previewImgGo = new GameObject("BorderPreview", typeof(RectTransform), typeof(Image));
                    previewImgGo.transform.SetParent(borderBtn.transform, false);
                    var prt = previewImgGo.GetComponent<RectTransform>();
                    prt.anchorMin = new Vector2(0f, 0.5f);
                    prt.anchorMax = new Vector2(0f, 0.5f);
                    prt.pivot = new Vector2(0f, 0.5f);
                    prt.anchoredPosition = new Vector2(6f, 0f);
                    prt.sizeDelta = new Vector2(24f, 24f);
                    var pImg = previewImgGo.GetComponent<Image>();
                    pImg.sprite = previewSprite;
                    pImg.color = GetBorderColor(modalRecipe.BorderColorIndex);
                    pImg.raycastTarget = false;
                }
            }

            int colorCount = templates?.BorderColors != null && templates.BorderColors.Length > 0
                ? Math.Min(10, templates.BorderColors.Length)
                : FallbackBorderColors.Length;
            var colorRow = CreateRow(modalBodyRoot, 38f, 8f);
            var colorLbl = CreateText("BorderColorLbl", colorRow.transform, "边框颜色：", 14, InkAccent, FontStyles.Bold);
            AddLayoutElement(colorLbl.gameObject, minW: 78f, prefW: 80f);
            for (int cIdx = 0; cIdx < colorCount; cIdx++)
            {
                int capturedColorIdx = cIdx;
                bool isSel = modalRecipe.BorderColorIndex == capturedColorIdx;
                var swatchBtn = new GameObject($"ColorSwatch_{cIdx}", typeof(RectTransform), typeof(Image));
                swatchBtn.transform.SetParent(colorRow.transform, false);
                var sImg = swatchBtn.GetComponent<Image>();
                sImg.color = GetBorderColor(capturedColorIdx);
                AddLayoutElement(swatchBtn, minW: 32f, prefW: 32f, minH: 30f, prefH: 30f);

                var outline = swatchBtn.AddComponent<Outline>();
                outline.effectColor = isSel ? LightGold : new Color(0.25f, 0.18f, 0.10f, 0.9f);
                outline.effectDistance = isSel ? new Vector2(2.5f, -2.5f) : new Vector2(1f, -1f);

                var ob = swatchBtn.AddComponent<OwlcatButton>();
                ob.Interactable = true;
                ob.OnLeftClick.AddListener(() =>
                {
                    modalRecipe.BorderColorIndex = capturedColorIdx;
                    RefreshModalContent(unit);
                });
            }

            // 6. Pinned Modal Footer Actions
            Transform footerTarget = modalFooterRoot != null ? (Transform)modalFooterRoot : modalBodyRoot;
            if (modalFooterRoot != null)
                ClearChildren(modalFooterRoot);

            CreateNativeButton(footerTarget, "清空槽位", () =>
            {
                modalExplicitSlots.Clear();
                modalExpandedGroupId = null;
                modalRecipe = modalProvider.CreateDefaultRecipe();
                modalProvider.NormalizeRecipe(desc, modalRecipe);
                SyncSlotsFromRecipe(desc);
                RefreshModalContent(unit);
            }, width: 120f, height: 36f);

            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(footerTarget, false);
            AddLayoutElement(spacer, flexW: 1f);

            CreateNativeButton(footerTarget, "取消", CloseModal, width: 100f, height: 36f);

            string submitLabel = modalEditingEntry != null ? "保存修改" : "登录至法术书";
            CreateNativeButton(footerTarget, submitLabel, () =>
            {
                string finalName = modalNameInput != null ? modalNameInput.text : modalDraftName;
                modalDraftName = finalName;
                bool ok = modalEditingEntry != null
                    ? SpheresRules.UpdateCustomSpellInBook(unit, modalEditingEntry, modalDraftCircle, finalName, modalProvider, modalRecipe)
                    : SpheresRules.RegisterCustomSpellToBook(unit, modalDraftCircle, finalName, modalProvider, modalRecipe);

                if (ok)
                {
                    statusMessage = $"已将「{finalName}」登录至魔域法术书 {modalDraftCircle} 环！";
                    CloseModal();
                }
                else
                {
                    statusMessage = $"登录失败：该模板（{modalRecipe.TemplateKey}）已达到最大槽位上限（{modalProvider.GetCustomSlotCount(modalRecipe.TemplateKey)} 个）。";
                }
                Refresh();
            }, width: 156f, height: 36f, selected: true);

            ForceRebuild();
        }

        private GameObject CreateSlotColumn(Transform parent, string name, int[] indices, UnitEntityData unit)
        {
            var col = new GameObject(name, typeof(RectTransform));
            col.transform.SetParent(parent, false);
            var vlg = col.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            foreach (int slotIdx in indices)
            {
                var entry = modalSlots[slotIdx];
                Sprite slotIcon = entry != null
                    ? (modalProvider?.GetOptionIcon(entry.Category, entry.ValueId) ?? modalProvider?.GetIcon(modalRecipe))
                    : null;
                var box = CreateNativeCardItem(
                    col.transform,
                    entry != null ? $"{entry.Title}  ×" : $"空白天赋槽 #{slotIdx + 1}",
                    entry != null ? entry.Subtitle : "拖入上方天赋或点击填入",
                    slotIcon,
                    null,
                    0,
                    entry != null,
                    compact: true);

                var drop = box.AddComponent<SphereTalentDropSlot>();
                drop.SlotIndex = slotIdx;
                drop.OnDropItem = (idx, item) => ApplySlotTalent(unit, idx, item);
                drop.OnClickSlot = idx => RemoveSlotTalent(unit, idx);
            }
            return col;
        }

        private void SetModalDetailLive(string title, string desc, Sprite icon)
        {
            modalDetailTitle = title;
            modalDetailDesc = desc;
            modalDetailIcon = icon;
            if (modalDetailTitleTmp != null) modalDetailTitleTmp.text = title ?? "";
            if (modalDetailDescTmp != null) modalDetailDescTmp.text = desc ?? "";
            if (modalDetailIconImg != null && icon != null) modalDetailIconImg.sprite = icon;
        }

        private sealed class TalentBarDesc
        {
            internal string Category;
            internal string ValueId;
            internal string Title;
            internal string Desc;
            internal Sprite Icon;
            internal string ExpandKey;
            internal List<WorkbenchOptionItem> SubItems;
        }

        private List<TalentBarDesc> CollectAvailableTalentBars(UnitDescriptor desc)
        {
            var result = new List<TalentBarDesc>();
            if (modalProvider == null) return result;

            var templatesList = modalProvider.GetTemplates(desc);
            if (templatesList.Count > 1)
            {
                foreach (var tmpl in templatesList)
                {
                    result.Add(new TalentBarDesc
                    {
                        Category = "Template",
                        ValueId = tmpl.Key,
                        Title = $"[{tmpl.Prefix}] {tmpl.Label}",
                        Desc = string.IsNullOrEmpty(tmpl.Description) ? "切换能力释放形态" : tmpl.Description,
                        Icon = modalProvider.GetOptionIcon("Template", tmpl.Key)
                    });
                }
            }

            foreach (var grp in modalProvider.GetChoiceGroups(desc, modalRecipe))
            {
                string category = "Group:" + grp.GroupId;
                var groupedMap = new Dictionary<string, TalentBarDesc>(StringComparer.Ordinal);
                foreach (var item in grp.Items)
                {
                    if (!string.IsNullOrEmpty(item.GroupKey))
                    {
                        string expKey = category + "|" + item.GroupKey;
                        if (!groupedMap.TryGetValue(expKey, out var bar))
                        {
                            string grpLabel = !string.IsNullOrEmpty(item.GroupLabel) ? item.GroupLabel : item.Label;
                            string costTag = item.ExtraSpCost > 0 ? $" (+{item.ExtraSpCost} SP)" : "";
                            bar = new TalentBarDesc
                            {
                                Category = category,
                                ValueId = item.Id,
                                Title = $"[{grp.Title}] {grpLabel}{costTag}",
                                Desc = string.IsNullOrEmpty(item.Description) ? grp.Title : item.Description,
                                Icon = item.Icon ?? modalProvider.GetOptionIcon(category, item.Id),
                                ExpandKey = expKey,
                                SubItems = new List<WorkbenchOptionItem>()
                            };
                            groupedMap[expKey] = bar;
                            result.Add(bar);
                        }
                        bar.SubItems.Add(item);
                    }
                    else
                    {
                        string costTag = item.ExtraSpCost > 0 ? $" (+{item.ExtraSpCost} SP)" : "";
                        result.Add(new TalentBarDesc
                        {
                            Category = category,
                            ValueId = item.Id,
                            Title = $"[{grp.Title}] {item.Label}{costTag}",
                            Desc = string.IsNullOrEmpty(item.Description) ? grp.Title : item.Description,
                            Icon = item.Icon ?? modalProvider.GetOptionIcon(category, item.Id)
                        });
                    }
                }
            }

            foreach (var tog in modalProvider.GetToggleOptions(desc, modalRecipe))
            {
                if (tog.ExtraSpCost >= 0) continue;
                result.Add(new TalentBarDesc
                {
                    Category = "Flag:" + tog.Id,
                    ValueId = tog.Id,
                    Title = $"[修饰] {tog.Label}",
                    Desc = string.IsNullOrEmpty(tog.Description) ? "天赋修饰" : tog.Description,
                    Icon = modalProvider.GetOptionIcon("Flag:" + tog.Id, tog.Id)
                });
            }

            return result;
        }

        // ---------- Native Prefab Instantiation Helpers ----------

        private void AddSectionHeader(string title) => AddSectionHeaderTo(contentRoot, title);
        private void AddModalSectionHeader(string title) => AddSectionHeaderTo(modalBodyRoot, title);

        private void AddSectionHeaderTo(Transform parent, string title)
        {
            if (templates?.HeaderH2Prefab != null)
            {
                var hGo = Instantiate(templates.HeaderH2Prefab, parent, false);
                hGo.name = "Header_" + title;
                hGo.SetActive(true);
                hGo.transform.localScale = Vector3.one;
                foreach (var csf in hGo.GetComponents<ContentSizeFitter>()) DestroyImmediate(csf);
                var lbl = hGo.transform.Find("Label")?.GetComponent<TextMeshProUGUI>() ?? hGo.GetComponentInChildren<TextMeshProUGUI>(true);
                if (lbl != null)
                {
                    if (templates.BodyFont != null) lbl.font = templates.BodyFont;
                    if (templates.BodyFontMaterial != null) lbl.fontSharedMaterial = templates.BodyFontMaterial;
                    lbl.enableAutoSizing = false;
                    lbl.fontSize = 16f;
                    lbl.color = InkPrimary;
                    lbl.text = title;
                }
                AddLayoutElement(hGo, minH: 38f, prefH: 38f, flexW: 1f);
                return;
            }
            if (templates?.SectionHeaderSprite != null)
            {
                var hGo = new GameObject("Header_" + title, typeof(RectTransform), typeof(Image));
                hGo.transform.SetParent(parent, false);
                hGo.transform.localScale = Vector3.one;
                var hImg = hGo.GetComponent<Image>();
                hImg.sprite = templates.SectionHeaderSprite;
                hImg.type = templates.SectionHeaderSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                hImg.color = templates.SectionHeaderColor;

                var lbl = CreateText("Label", hGo.transform, title, 16, InkPrimary, FontStyles.Bold);
                lbl.alignment = TextAlignmentOptions.MidlineLeft;
                lbl.enableAutoSizing = false;
                var lRt = lbl.rectTransform;
                lRt.anchorMin = Vector2.zero;
                lRt.anchorMax = Vector2.one;
                lRt.offsetMin = new Vector2(14f, 0f);
                lRt.offsetMax = new Vector2(-14f, 0f);

                AddLayoutElement(hGo, minH: 36f, prefH: 36f, flexW: 1f);
                return;
            }
            var txt = CreateText("Header_" + title, parent, title, 16, InkAccent, FontStyles.Bold);
            AddLayoutElement(txt.gameObject, minH: 28f, prefH: 28f, flexW: 1f);
        }

        private sealed class NativeCardHandle
        {
            internal GameObject Root;
            internal Transform ActionParent;
        }

        private void AddNativeInfoCard(string title, string body, Sprite icon = null)
        {
            AddNativeCardItemTo(contentRoot, title, body, icon, null, 0, false);
        }

        private NativeCardHandle AddNativeActionCard(string title, string desc, Sprite icon, Action onClick, int borderIndex = 0, int borderColorIndex = 0)
        {
            return AddNativeCardItemTo(contentRoot, title, desc, icon, onClick, borderIndex, false, borderColorIndex);
        }

        private Sprite GetBorderSprite(int borderIndex)
        {
            if (borderIndex <= 0 || templates?.BorderSprites == null) return null;
            int idx = borderIndex - 1;
            if (idx < 0 || idx >= templates.BorderSprites.Length) return null;
            return templates.BorderSprites[idx];
        }

        private Color GetBorderColor(int colorIndex)
        {
            if (templates?.BorderColors != null && templates.BorderColors.Length > 0)
            {
                int idx = Math.Max(0, Math.Min(colorIndex, templates.BorderColors.Length - 1));
                Color c = templates.BorderColors[idx];
                if (c.a < 0.1f) c.a = 1f;
                return c;
            }
            int fbIdx = Math.Max(0, Math.Min(colorIndex, FallbackBorderColors.Length - 1));
            return FallbackBorderColors[fbIdx];
        }

        private void EnsureOpaqueParchmentBackdrop(GameObject windowGo, string name)
        {
            if (windowGo == null) return;
            var existing = windowGo.transform.Find(name);
            if (existing != null) return;

            var bgGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(windowGo.transform, false);
            bgGo.transform.SetAsFirstSibling();

            var bgLe = bgGo.AddComponent<LayoutElement>();
            bgLe.ignoreLayout = true;

            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            var bgImg = bgGo.GetComponent<Image>();
            if (templates?.CardBgSprite != null)
            {
                bgImg.sprite = templates.CardBgSprite;
                bgImg.type = templates.CardBgSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                bgImg.color = new Color(0.95f, 0.91f, 0.83f, 0.99f);
            }
            else
            {
                bgImg.color = new Color(0.84f, 0.77f, 0.65f, 0.99f);
            }

            var outer = bgGo.AddComponent<Outline>();
            outer.effectColor = new Color(0.32f, 0.22f, 0.10f, 0.95f);
            outer.effectDistance = new Vector2(2f, -2f);
        }

        private void UpdateButtonVisual(GameObject btnGo, bool selected, bool interactable)
        {
            if (btnGo == null) return;
            bool useLightNativeBtn = templates?.NativeButtonSprite != null
                && !(templates.NativeButtonSprite.name ?? "").Contains("HudLog");
            var img = btnGo.GetComponent<Image>();
            if (img != null)
            {
                if (!useLightNativeBtn || img.sprite == null)
                {
                    img.color = !interactable
                        ? new Color(0.70f, 0.64f, 0.54f, 0.72f)
                        : (selected ? new Color(0.86f, 0.72f, 0.44f, 1f) : new Color(0.78f, 0.68f, 0.52f, 0.96f));
                }
                else
                {
                    Color baseCol = templates.NativeButtonColor;
                    if (baseCol.r < 0.25f && baseCol.g < 0.25f && baseCol.b < 0.25f)
                        baseCol = Color.white;
                    img.color = !interactable
                        ? new Color(baseCol.r * 0.70f, baseCol.g * 0.70f, baseCol.b * 0.70f, 0.75f)
                        : (selected ? new Color(1f, 0.92f, 0.70f, 1f) : baseCol);
                }
            }
            var tmp = btnGo.GetComponentInChildren<TextMeshProUGUI>(true);
            if (tmp != null)
            {
                if (!useLightNativeBtn)
                {
                    tmp.color = !interactable
                        ? new Color(0.38f, 0.31f, 0.23f, 1f)
                        : (selected ? new Color(0.32f, 0.08f, 0.04f, 1f) : InkPrimary);
                }
                else
                {
                    Color txtCol = templates.NativeButtonTextColor;
                    if (txtCol.a < 0.2f) txtCol = LightIvory;
                    tmp.color = !interactable
                        ? new Color(txtCol.r * 0.65f, txtCol.g * 0.65f, txtCol.b * 0.65f, 1f)
                        : (selected ? LightGold : txtCol);
                }
            }
        }

        private NativeCardHandle AddNativeCardItemTo(Transform parent, string title, string body, Sprite icon, Action onClick, int borderIndex, bool selected, int borderColorIndex = 0)
        {
            var go = CreateNativeCardItem(parent, title, body, icon, onClick, borderIndex, selected, compact: false, borderColorIndex: borderColorIndex);
            var actionTr = go.transform.Find("ActionContainer") ?? go.transform;
            return new NativeCardHandle
            {
                Root = go,
                ActionParent = actionTr
            };
        }

        private GameObject CreateNativeCardItem(
            Transform parent,
            string title,
            string desc,
            Sprite icon,
            Action onClick,
            int borderIndex,
            bool selected,
            bool compact = false,
            int borderColorIndex = 0)
        {
            var go = new GameObject("Card_" + title, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            var bgImg = go.GetComponent<Image>();
            if (templates?.CardBgSprite != null)
            {
                bgImg.sprite = templates.CardBgSprite;
                bgImg.type = templates.CardBgSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                bgImg.color = selected
                    ? new Color(0.98f, 0.90f, 0.72f, 0.92f)
                    : new Color(0.94f, 0.89f, 0.80f, 0.78f);
            }
            else
            {
                bgImg.color = selected
                    ? new Color(0.95f, 0.87f, 0.67f, 0.90f)
                    : new Color(0.91f, 0.85f, 0.73f, 0.62f);

                var outline = go.AddComponent<Outline>();
                outline.effectColor = selected ? new Color(0.66f, 0.44f, 0.14f, 0.95f) : new Color(0.45f, 0.34f, 0.19f, 0.55f);
                outline.effectDistance = new Vector2(1f, -1f);
            }

            var hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = compact ? new RectOffset(10, 10, 6, 6) : new RectOffset(12, 12, 8, 8);
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            if (icon != null)
            {
                float iconSize = compact ? 38f : 44f;
                var iconBox = new GameObject("IconPlace", typeof(RectTransform), typeof(Image));
                iconBox.transform.SetParent(go.transform, false);
                var boxImg = iconBox.GetComponent<Image>();
                boxImg.color = new Color(0.22f, 0.15f, 0.09f, 1f);
                AddLayoutElement(iconBox, minW: iconSize, prefW: iconSize, minH: iconSize, prefH: iconSize);

                var spriteGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                spriteGo.transform.SetParent(iconBox.transform, false);
                var sRt = spriteGo.GetComponent<RectTransform>();
                sRt.anchorMin = Vector2.zero;
                sRt.anchorMax = Vector2.one;
                sRt.offsetMin = new Vector2(2f, 2f);
                sRt.offsetMax = new Vector2(-2f, -2f);
                var sImg = spriteGo.GetComponent<Image>();
                sImg.sprite = icon;
                sImg.preserveAspect = true;
                sImg.raycastTarget = false;

                if (borderIndex > 0)
                {
                    AttachNativeBorderOverlay(iconBox.transform, borderIndex, borderColorIndex);
                }
                else if (templates?.IconFrameSprite != null)
                {
                    var frameGo = new GameObject("NativeFrame", typeof(RectTransform), typeof(Image));
                    frameGo.transform.SetParent(iconBox.transform, false);
                    var frt = frameGo.GetComponent<RectTransform>();
                    frt.anchorMin = Vector2.zero;
                    frt.anchorMax = Vector2.one;
                    frt.offsetMin = Vector2.zero;
                    frt.offsetMax = Vector2.zero;
                    var fImg = frameGo.GetComponent<Image>();
                    fImg.sprite = templates.IconFrameSprite;
                    fImg.type = templates.IconFrameSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                    fImg.raycastTarget = false;
                }
            }

            var textCol = new GameObject("TextColumn", typeof(RectTransform));
            textCol.transform.SetParent(go.transform, false);
            var textVlg = textCol.AddComponent<VerticalLayoutGroup>();
            textVlg.spacing = 2f;
            textVlg.childControlWidth = true;
            textVlg.childControlHeight = true;
            textVlg.childForceExpandWidth = true;
            textVlg.childForceExpandHeight = false;
            AddLayoutElement(textCol, flexW: 1f);

            var titleTmp = CreateText("Title", textCol.transform, title, compact ? 13 : 14, InkAccent, FontStyles.Bold);
            titleTmp.raycastTarget = false;

            if (!string.IsNullOrEmpty(desc))
            {
                var descTmp = CreateText("Description", textCol.transform, desc, compact ? 12 : 13, InkPrimary);
                descTmp.raycastTarget = false;
            }

            var actionContainer = new GameObject("ActionContainer", typeof(RectTransform));
            actionContainer.transform.SetParent(go.transform, false);
            var actHlg = actionContainer.AddComponent<HorizontalLayoutGroup>();
            actHlg.spacing = 6f;
            actHlg.childAlignment = TextAnchor.MiddleRight;
            actHlg.childControlWidth = true;
            actHlg.childControlHeight = true;
            actHlg.childForceExpandWidth = false;
            actHlg.childForceExpandHeight = false;

            var cardLe = go.AddComponent<LayoutElement>();
            cardLe.minHeight = compact ? 52f : 58f;
            cardLe.flexibleWidth = 1f;

            if (onClick != null)
            {
                var btn = go.AddComponent<OwlcatButton>();
                btn.Interactable = true;
                btn.OnLeftClick.AddListener(() => onClick());
            }

            return go;
        }

        private void AttachNativeBorderOverlay(Transform parent, int borderIndex, int borderColorIndex = 0)
        {
            if (parent == null || borderIndex <= 0) return;
            var borderSprite = GetBorderSprite(borderIndex);
            if (borderSprite == null) return;
            var bGo = new GameObject("NativeBorder", typeof(RectTransform), typeof(Image));
            bGo.transform.SetParent(parent, false);
            var brt = bGo.GetComponent<RectTransform>();
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            var bImg = bGo.GetComponent<Image>();
            bImg.sprite = borderSprite;
            bImg.color = GetBorderColor(borderColorIndex);
            bImg.raycastTarget = false;
        }

        private void CreateAbilitySlotPreview(Transform parent, Sprite icon, int borderIndex, float size, int borderColorIndex = 0)
        {
            if (templates?.MixerSlotPrefab != null)
            {
                var go = Instantiate(templates.MixerSlotPrefab, parent, false);
                go.name = "CenterAbilitySlot";
                go.SetActive(true);
                foreach (var c in go.GetComponents<SpellbookMixerSlotPCView>()) DestroyImmediate(c);
                AddLayoutElement(go, minW: size, prefW: size, minH: size, prefH: size);

                var iconTr = go.transform.Find("Icon") ?? go.transform.Find("Mask/Icon");
                var iconImg = iconTr?.GetComponent<Image>() ?? go.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.gameObject.name.Contains("Icon"));
                if (iconImg != null && icon != null)
                {
                    iconImg.sprite = icon;
                    iconImg.color = Color.white;
                }
                var borderTr = go.transform.Find("DecorationBorder");
                var borderImg = borderTr?.GetComponent<Image>();
                var borderSprite = GetBorderSprite(borderIndex);
                if (borderImg != null)
                {
                    borderImg.gameObject.SetActive(borderSprite != null);
                    if (borderSprite != null)
                    {
                        borderImg.sprite = borderSprite;
                        borderImg.color = GetBorderColor(borderColorIndex);
                    }
                }
                return;
            }

            var box = new GameObject("IconBox", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(parent, false);
            box.GetComponent<Image>().color = new Color(0.22f, 0.14f, 0.09f, 1f);
            AddLayoutElement(box, minW: size, prefW: size, minH: size, prefH: size);
            if (icon != null)
            {
                var iconGo = new GameObject("Sprite", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(box.transform, false);
                var irt = iconGo.GetComponent<RectTransform>();
                irt.anchorMin = Vector2.zero;
                irt.anchorMax = Vector2.one;
                irt.offsetMin = new Vector2(4f, 4f);
                irt.offsetMax = new Vector2(-4f, -4f);
                var img = iconGo.GetComponent<Image>();
                img.sprite = icon;
                img.preserveAspect = true;
            }
            AttachNativeBorderOverlay(box.transform, borderIndex, borderColorIndex);
        }

        private static float EstimateCardHeight(string desc)
        {
            if (string.IsNullOrEmpty(desc)) return 56f;
            int lines = 1;
            for (int i = 0; i < desc.Length; i++)
                if (desc[i] == '\n') lines++;
            lines += desc.Length / 48;
            return Math.Max(68f, 34f + lines * 20f);
        }

        private GameObject CreateNativeButton(
            Transform parent,
            string label,
            Action onClick,
            float width = 0f,
            float height = 34f,
            bool selected = false,
            bool interactable = true,
            float flexW = 0f)
        {
            return CreateNativeButton(parent, label, onClick, width, height, selected, interactable, flexW, out _);
        }

        private GameObject CreateNativeButton(
            Transform parent,
            string label,
            Action onClick,
            float width,
            float height,
            bool selected,
            bool interactable,
            float flexW,
            out GameObject selectedGlowOut)
        {
            selectedGlowOut = null;

            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one;

            var bgImg = go.GetComponent<Image>();
            bool useNativeBtnSprite = templates?.NativeButtonSprite != null
                && !(templates.NativeButtonSprite.name ?? "").Contains("HudLog");
            Color btnTxtColor;
            if (useNativeBtnSprite)
            {
                bgImg.sprite = templates.NativeButtonSprite;
                bgImg.type = templates.NativeButtonSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                Color baseCol = templates.NativeButtonColor;
                if (baseCol.r < 0.25f && baseCol.g < 0.25f && baseCol.b < 0.25f)
                    baseCol = Color.white;
                bgImg.color = !interactable
                    ? new Color(baseCol.r * 0.70f, baseCol.g * 0.70f, baseCol.b * 0.70f, 0.75f)
                    : (selected ? new Color(1f, 0.92f, 0.70f, 1f) : baseCol);
                Color txtCol = templates.NativeButtonTextColor;
                if (txtCol.a < 0.2f) txtCol = LightIvory;
                btnTxtColor = !interactable
                    ? new Color(txtCol.r * 0.65f, txtCol.g * 0.65f, txtCol.b * 0.65f, 1f)
                    : (selected ? LightGold : txtCol);
            }
            else
            {
                if (templates?.CardBgSprite != null)
                {
                    bgImg.sprite = templates.CardBgSprite;
                    bgImg.type = templates.CardBgSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                }
                bgImg.color = !interactable
                    ? new Color(0.70f, 0.64f, 0.54f, 0.72f)
                    : (selected ? new Color(0.86f, 0.72f, 0.44f, 1f) : new Color(0.78f, 0.68f, 0.52f, 0.96f));

                var outline = go.AddComponent<Outline>();
                outline.effectColor = selected ? new Color(0.58f, 0.36f, 0.10f, 1f) : new Color(0.45f, 0.33f, 0.18f, 0.85f);
                outline.effectDistance = new Vector2(1f, -1f);
                btnTxtColor = !interactable
                    ? new Color(0.38f, 0.31f, 0.23f, 1f)
                    : (selected ? new Color(0.32f, 0.08f, 0.04f, 1f) : InkPrimary);
            }

            var ob = go.AddComponent<OwlcatButton>();
            ob.Interactable = interactable;
            if (onClick != null) ob.OnLeftClick.AddListener(() => onClick());

            var tmp = CreateText("Label", go.transform, label, 14, btnTxtColor, selected ? FontStyles.Bold : FontStyles.Normal);
            if (templates?.ButtonFont != null) tmp.font = templates.ButtonFont;
            if (templates?.ButtonFontMaterial != null) tmp.fontSharedMaterial = templates.ButtonFontMaterial;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = false;
            tmp.enableAutoSizing = false;
            tmp.raycastTarget = false;

            var tRt = tmp.rectTransform;
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.offsetMin = new Vector2(6f, 2f);
            tRt.offsetMax = new Vector2(-6f, -2f);

            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = false;
            le.minHeight = height;
            le.preferredHeight = height;
            if (width > 0f)
            {
                le.minWidth = width;
                le.preferredWidth = width;
                le.flexibleWidth = 0f;
            }
            else if (flexW > 0f)
            {
                le.flexibleWidth = flexW;
            }
            return go;
        }

        private TMP_InputField CreateNativeInputField(Transform parent, string initialText, Action<string> onChanged)
        {
            var fbGo = new GameObject("InputField", typeof(RectTransform), typeof(Image));
            fbGo.transform.SetParent(parent, false);
            var fbImg = fbGo.GetComponent<Image>();
            if (templates?.CardBgSprite != null)
            {
                fbImg.sprite = templates.CardBgSprite;
                fbImg.type = templates.CardBgSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                fbImg.color = new Color(0.97f, 0.94f, 0.87f, 0.98f);
            }
            else
            {
                fbImg.color = new Color(0.95f, 0.91f, 0.82f, 0.98f);
                var outline = fbGo.AddComponent<Outline>();
                outline.effectColor = new Color(0.45f, 0.34f, 0.19f, 0.90f);
                outline.effectDistance = new Vector2(1f, -1f);
            }

            var textArea = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            textArea.transform.SetParent(fbGo.transform, false);
            var taRt = textArea.GetComponent<RectTransform>();
            taRt.anchorMin = Vector2.zero;
            taRt.anchorMax = Vector2.one;
            taRt.offsetMin = new Vector2(8f, 4f);
            taRt.offsetMax = new Vector2(-8f, -4f);

            var textTmp = CreateText("Text", textArea.transform, "", 14, InkPrimary);
            textTmp.enableWordWrapping = false;
            textTmp.alignment = TextAlignmentOptions.MidlineLeft;
            var textRt = textTmp.rectTransform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;

            var fbInput = fbGo.AddComponent<TMP_InputField>();
            fbInput.textViewport = taRt;
            fbInput.textComponent = textTmp;
            if (templates?.BodyFont != null) fbInput.fontAsset = templates.BodyFont;
            fbInput.characterLimit = 32;
            fbInput.text = initialText ?? "";
            fbInput.onValueChanged.AddListener(val => onChanged?.Invoke(val));
            return fbInput;
        }

        private GameObject CreateAutoRow(Transform parent, float spacing)
        {
            var go = new GameObject("AutoRow", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.UpperLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            return go;
        }

        private GameObject CreateRow(Transform parent, float height, float spacing)
        {
            var go = new GameObject("Row", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            AddLayoutElement(go, minH: height, prefH: height);
            return go;
        }

        private TextMeshProUGUI CreateText(string name, Transform parent, string text, float fontSize, Color color, FontStyles style = FontStyles.Normal)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (templates?.BodyFont != null) tmp.font = templates.BodyFont;
            if (templates?.BodyFontMaterial != null) tmp.fontSharedMaterial = templates.BodyFontMaterial;
            tmp.text = text ?? "";
            tmp.fontSize = Mathf.Round(fontSize);
            tmp.enableAutoSizing = false;
            tmp.color = color;
            tmp.fontStyle = style;
            tmp.enableWordWrapping = true;
            tmp.richText = true;
            return tmp;
        }

        private static void AddLayoutElement(GameObject go, float minW = -1f, float prefW = -1f, float flexW = -1f, float minH = -1f, float prefH = -1f)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (minW >= 0f) le.minWidth = minW;
            if (prefW >= 0f) le.preferredWidth = prefW;
            if (flexW >= 0f) le.flexibleWidth = flexW;
            if (minH >= 0f) le.minHeight = minH;
            if (prefH >= 0f) le.preferredHeight = prefH;
        }

        private static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                child.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(child);
            }
        }

        private static void ClearChildrenImmediate(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
                UnityEngine.Object.DestroyImmediate(parent.GetChild(i).gameObject);
        }
    }
}
