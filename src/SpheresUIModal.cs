// Shared service-page controls and native spellbook icon borders.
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
        // ---------- Native Prefab Instantiation Helpers ----------

        private void AddSectionHeader(string title) => AddSectionHeaderTo(contentRoot, title);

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

                var lbl = CreateText("Label", hGo.transform, title, 16, InkPrimary);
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
            var txt = CreateText("Header_" + title, parent, title, 16, InkAccent);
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

            var titleTmp = CreateText("Title", textCol.transform, title, compact ? 13 : 14, InkAccent);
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

            var tmp = CreateText("Label", go.transform, label, 15, btnTxtColor);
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

            var textTmp = CreateText("Text", textArea.transform, "", 16, InkPrimary);
            textTmp.richText = false;
            textTmp.raycastTarget = false;
            textTmp.enableWordWrapping = false;
            textTmp.alignment = TextAlignmentOptions.MidlineLeft;
            var textRt = textTmp.rectTransform;
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = Vector2.zero;
            textRt.offsetMax = Vector2.zero;

            var fbInput = fbGo.AddComponent<TMP_InputField>();
            fbInput.textViewport = taRt;
            fbInput.richText = false;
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

        private TextMeshProUGUI CreateText(string name, Transform parent, string text, float fontSize, Color color)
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
            tmp.fontStyle = FontStyles.Normal;
            tmp.fontWeight = FontWeight.Regular;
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
