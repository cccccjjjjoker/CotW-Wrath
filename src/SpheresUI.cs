// Spheres of Power: native service window with a dedicated three-pane editor.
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
    internal static class SpheresUI
    {
        // VisualAdjustments2 uses 50 and DCE's augmentation window uses 51.
        // Every entry point, label and visibility hook must use this same ID.
        internal const ServiceWindowsType SpheresWindowType = (ServiceWindowsType)52;

        // The native selector binds by index. LocalMap is omitted on the global map
        // and VA2 expects the final entry, so anchor both lists to Spellbook.
        internal static int MenuInsertIndex(int spellbook, int visual, int count)
            => spellbook >= 0 ? spellbook + 1 : visual >= 0 ? visual : count;

        private static GameObject holder;
        private static SpheresHotkeyBehaviour hotkeyBehaviour;
        private static Action<string> Log = _ => { };

        internal static ServiceWindowsVM ActiveServiceWindowsVM;
        internal static SpheresServicePagePCView ActivePageView;

        internal static void Install(Action<string> log)
        {
            if (log != null) Log = log;
            if (holder != null && hotkeyBehaviour != null) return;
            holder = new GameObject("CotW_SpheresUI");
            UnityEngine.Object.DontDestroyOnLoad(holder);
            holder.hideFlags = HideFlags.HideAndDontSave;
            hotkeyBehaviour = holder.AddComponent<SpheresHotkeyBehaviour>();
        }

        internal static void Open()
        {
            var vm = ActiveServiceWindowsVM;
            if (vm == null) return;
            ActivePageView?.SelectWorkbenchTab();
            if (vm.CurrentWindow != SpheresWindowType)
                vm.HandleOpenWindowOfType(SpheresWindowType);
            else
                ActivePageView?.Refresh();
        }

        internal static void Toggle()
        {
            var vm = ActiveServiceWindowsVM;
            if (vm == null) return;
            if (vm.CurrentWindow == SpheresWindowType)
                vm.HandleCloseAll();
            else
                vm.HandleOpenWindowOfType(SpheresWindowType);
        }

        internal static void LogInfo(string msg) => Log(msg);
        internal static void LogError(string msg) => Log(msg);
    }

    internal static class SpheresHotkeySettings
    {
        private const string FileName = "spheres-hotkey.json";
        private static readonly object Gate = new object();
        private static bool loaded;
        private static KeyCode key = KeyCode.P;
        private static bool ctrl;
        private static bool alt;
        private static bool shift;

        internal static bool IsCapturingHotkey;

        internal static readonly KeyCode[] CapturableKeys = BuildCapturableKeys();

        private static KeyCode[] BuildCapturableKeys()
        {
            var list = new List<KeyCode>();
            var seen = new HashSet<int>();
            foreach (KeyCode k in Enum.GetValues(typeof(KeyCode)))
            {
                int code = (int)k;
                if (!seen.Add(code)) continue;
                if (k == KeyCode.None || k == KeyCode.Escape) continue;
                if (k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6) continue;
                if (k >= KeyCode.JoystickButton0) continue;
                if (IsModifierKey(k)) continue;
                list.Add(k);
            }
            return list.ToArray();
        }

        internal static bool IsModifierKey(KeyCode k) =>
            k == KeyCode.LeftControl || k == KeyCode.RightControl ||
            k == KeyCode.LeftAlt || k == KeyCode.RightAlt || k == KeyCode.AltGr ||
            k == KeyCode.LeftShift || k == KeyCode.RightShift ||
            k == KeyCode.LeftCommand || k == KeyCode.RightCommand ||
            k == KeyCode.LeftWindows || k == KeyCode.RightWindows ||
            k == KeyCode.LeftApple || k == KeyCode.RightApple;

        internal static KeyCode Key { get { EnsureLoaded(); return key; } }
        internal static bool Ctrl { get { EnsureLoaded(); return ctrl; } }
        internal static bool Alt { get { EnsureLoaded(); return alt; } }
        internal static bool Shift { get { EnsureLoaded(); return shift; } }
        internal static bool IsDefault { get { EnsureLoaded(); return key == KeyCode.P && !ctrl && !alt && !shift; } }

        private static string FilePath
        {
            get
            {
                try
                {
                    var dir = Path.GetDirectoryName(typeof(SpheresHotkeySettings).Assembly.Location);
                    if (!string.IsNullOrEmpty(dir)) return Path.Combine(dir, FileName);
                }
                catch { }
                return null;
            }
        }

        private static void EnsureLoaded()
        {
            lock (Gate)
            {
                if (loaded) return;
                loaded = true;
                Load();
            }
        }

        private static void Load()
        {
            try
            {
                var path = FilePath;
                if (path == null || !File.Exists(path)) return;
                var text = File.ReadAllText(path);
                var keyMatch = Regex.Match(text, "\"key\"\\s*:\\s*\"([^\"]+)\"");
                if (keyMatch.Success && Enum.TryParse<KeyCode>(keyMatch.Groups[1].Value, true, out var parsed) &&
                    parsed != KeyCode.None && parsed != KeyCode.Escape && !IsModifierKey(parsed))
                {
                    key = parsed;
                }
                var ctrlMatch = Regex.Match(text, "\"ctrl\"\\s*:\\s*(true|false)");
                if (ctrlMatch.Success) ctrl = ctrlMatch.Groups[1].Value == "true";
                var altMatch = Regex.Match(text, "\"alt\"\\s*:\\s*(true|false)");
                if (altMatch.Success) alt = altMatch.Groups[1].Value == "true";
                var shiftMatch = Regex.Match(text, "\"shift\"\\s*:\\s*(true|false)");
                if (shiftMatch.Success) shift = shiftMatch.Groups[1].Value == "true";
            }
            catch { }
        }

        private static void Save()
        {
            try
            {
                var path = FilePath;
                if (path == null) return;
                File.WriteAllText(path,
                    "{\n" +
                    "  \"key\": \"" + key + "\",\n" +
                    "  \"ctrl\": " + (ctrl ? "true" : "false") + ",\n" +
                    "  \"alt\": " + (alt ? "true" : "false") + ",\n" +
                    "  \"shift\": " + (shift ? "true" : "false") + "\n" +
                    "}\n");
            }
            catch { }
        }

        internal static void Set(KeyCode newKey, bool newCtrl, bool newAlt, bool newShift)
        {
            lock (Gate)
            {
                loaded = true;
                key = newKey;
                ctrl = newCtrl;
                alt = newAlt;
                shift = newShift;
                Save();
            }
            SpheresSpellbookViewPatch.RefreshAllLabels();
        }

        internal static void ResetToDefault()
        {
            Set(KeyCode.P, false, false, false);
        }

        internal static bool IsTriggeredThisFrame()
        {
            EnsureLoaded();
            if (!Input.GetKeyDown(key)) return false;
            bool ctrlDown = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool altDown = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool shiftDown = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            return ctrlDown == ctrl && altDown == alt && shiftDown == shift;
        }

        internal static string FormatHotkey()
        {
            EnsureLoaded();
            var parts = new List<string>(4);
            if (ctrl) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            parts.Add(FormatKeyName(key));
            return string.Join("+", parts);
        }

        private static string FormatKeyName(KeyCode k)
        {
            if (k >= KeyCode.Alpha0 && k <= KeyCode.Alpha9)
                return ((int)(k - KeyCode.Alpha0)).ToString();
            if (k >= KeyCode.Keypad0 && k <= KeyCode.Keypad9)
                return "Num" + (int)(k - KeyCode.Keypad0);
            switch (k)
            {
                case KeyCode.BackQuote: return "`";
                case KeyCode.Minus: return "-";
                case KeyCode.Equals: return "=";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                case KeyCode.Backslash: return "\\";
                case KeyCode.Semicolon: return ";";
                case KeyCode.Quote: return "'";
                case KeyCode.Comma: return ",";
                case KeyCode.Period: return ".";
                case KeyCode.Slash: return "/";
                default: return k.ToString();
            }
        }
    }

    internal sealed class SpheresHotkeyBehaviour : MonoBehaviour
    {
        private void Update()
        {
            if (SpheresHotkeySettings.IsCapturingHotkey) return;
            if (!SpheresHotkeySettings.IsTriggeredThisFrame()) return;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected != null)
            {
                var tmpInput = selected.GetComponent<TMP_InputField>();
                if (tmpInput != null && tmpInput.isFocused) return;
                var uguiInput = selected.GetComponent<InputField>();
                if (uguiInput != null && uguiInput.isFocused) return;
            }
            SpheresUI.Toggle();
        }
    }

    internal sealed class NativeUiTemplates
    {
        internal TMP_FontAsset BodyFont;            // Clean parchment-ink font (from CharInfoFeature / Spellbook / CharGen card)
        internal Material BodyFontMaterial;         // Clean SDF material without top-bar glow/outline
        internal TMP_FontAsset ButtonFont;          // Button label font
        internal Material ButtonFontMaterial;       // Button label SDF material
        internal GameObject MenuBarTemplate;        // ServiceWindowMenuPCView
        internal GameObject MenuButtonTemplate;     // ServiceWindowMenuPCView/Top/Inventory
        internal GameObject CloseButtonTemplate;    // ServiceWindowMenuPCView/Top/Close
        internal Sprite CloseButtonSprite;          // Extracted from CloseButtonTemplate
        internal GameObject SubTabButtonTemplate;   // CharInfoMenuEntityView
        internal Sprite SectionHeaderSprite;        // Native parchment ribbon banner sprite
        internal Color SectionHeaderColor = Color.white;
        internal GameObject ScrollRectTemplate;     // Native ScrollRectExtended with WotR scrollbar
        internal GameObject FramedButtonTemplate;   // InventoryPCView/Inventory/SmartItemButton/FrameImage
        internal Sprite NativeButtonSprite;         // Extracted 9-sliced button sprite (Metamagic / WriteSpell)
        internal Color NativeButtonColor = Color.white;
        internal GameObject SelectedGlowTemplate;   // InventoryPCView/.../SwitchBar/All/Selected
        internal GameObject FeatureSelectorPrefab;  // ChargenPCView/.../FeatureSelectorView
        internal GameObject FeatureCardPrefab;      // CharGenFeatureSelectorPCView.SlotPrefabs[0]
        internal GameObject SearchInputPrefab;      // FeatureSelectorView/.../FeatureSearchView
        internal GameObject HeaderH2Prefab;         // FeatureSelectorView/HeaderH2
        internal GameObject MixerSlotPrefab;        // SpellbookMetamagicSelectorPCView.m_MixerSlotView
        internal Sprite CardBgSprite;               // Extracted from CharInfoFeature / SpellbookKnownSpell / FeatureCardPrefab
        internal Sprite IconFrameSprite;            // Extracted from SpellbookKnownSpell.m_StandardFrame / CharInfoFeature.m_SquareBorder
        internal Sprite ModalWindowSprite;          // Extracted from ServiceWindowsPCView/Background or VisualSettings
        internal Sprite ParchmentBgSprite;          // Opaque parchment background from ServiceWindowsPCView
        internal Sprite[] BorderSprites;            // UIRoot.SpellBookColors.Borders
        internal Color32[] BorderColors;            // UIRoot.SpellBookColors.Colors
        internal Color NativeButtonTextColor = new Color(0.94f, 0.90f, 0.82f, 1f);
        internal string LastDiagSummary;
    }

    // Native UGUI Page hosted inside ServiceWindowsPCView/Background/Windows
    internal sealed partial class SpheresServicePagePCView : MonoBehaviour
    {
        private Transform windowsRoot;
        private NativeUiTemplates templates;

        // Main window cloned from FeatureSelectorView (or native parchment container)
        private GameObject mainWindowGo;
        private TextMeshProUGUI mainHeaderLabel;
        private RectTransform contentRoot;
        private ScrollRectExtended mainScrollRectExt;
        private ScrollRect mainScrollRect;
        private readonly List<GameObject> subTabSelectedOverlays = new List<GameObject>();
        private readonly List<GameObject> subTabButtons = new List<GameObject>();


        private TextMeshProUGUI statusText;

        private int activeTab; // 0 = 总览与准备, 1 = 魔道源流, 2 = 能力工作台
        private string statusMessage = "";

        private static readonly string[] TabNames = { "总览与准备", "魔道源流", "能力工作台" };

        // Dark ink colors for native parchment background (matches WotR Chargen/Journal/Spellbook)
        private static readonly Color InkPrimary = new Color(0.14f, 0.10f, 0.06f, 1f);
        private static readonly Color InkAccent = new Color(0.45f, 0.12f, 0.08f, 1f);
        private static readonly Color LightGold = new Color(0.94f, 0.82f, 0.50f, 1f);
        private static readonly Color LightIvory = new Color(0.94f, 0.90f, 0.82f, 1f);

        private static readonly Color[] FallbackBorderColors =
        {
            new Color(0.55f, 0.46f, 0.28f, 1f),
            new Color(0.88f, 0.72f, 0.41f, 1f),
            new Color(0.42f, 0.71f, 0.88f, 1f),
            new Color(0.85f, 0.36f, 0.26f, 1f),
            new Color(0.50f, 0.79f, 0.42f, 1f),
            new Color(0.71f, 0.48f, 0.88f, 1f)
        };

        // Reflection fields for extracting native templates cleanly
        private static readonly FieldInfo CardNameField = AccessTools.Field(typeof(CharGenFeatureSelectorItemPCView), "m_FeatureNameText");
        private static readonly FieldInfo CardImageField = AccessTools.Field(typeof(CharGenFeatureSelectorItemPCView), "m_FeatureImage");
        private static readonly FieldInfo CardAcronymField = AccessTools.Field(typeof(CharGenFeatureSelectorItemPCView), "m_FeatureAcronymText");
        private static readonly FieldInfo CardNotAvailField = AccessTools.Field(typeof(CharGenFeatureSelectorItemPCView), "m_NotAvailableLabel");
        private static readonly FieldInfo CardRecField = AccessTools.Field(typeof(CharGenFeatureSelectorItemPCView), "m_RecommendationObject");
        private static readonly FieldInfo MenuEntityLabelField = AccessTools.Field(typeof(ServiceWindowsMenuEntityPCView), "m_Label");

        internal void Initialize(Transform winRoot, NativeUiTemplates initialTemplates)
        {
            windowsRoot = winRoot;
            templates = initialTemplates;

            var rootRt = gameObject.GetComponent<RectTransform>() ?? gameObject.AddComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            // Leave ServiceWindowsPCView's native background untouched!
            BuildSubTabBar();
            BuildMainContentWindow();
            BuildStatusFooter();

            gameObject.SetActive(false);
        }

        private void EnsureLazyTemplates()
        {
            if (templates == null) templates = new NativeUiTemplates();
            if (templates.BodyFont != null && templates.SubTabButtonTemplate != null && templates.NativeButtonSprite != null)
                return;

            var prevWindow = mainWindowGo;
            SpheresTemplateResolver.PopulateFromScene(windowsRoot, templates);
            if (templates.FeatureSelectorPrefab != null && (prevWindow == null || prevWindow.name == "FallbackWindow" || prevWindow.name == "CotW_SpheresNativeMainWindow"))
            {
                if (prevWindow != null) Destroy(prevWindow);
                BuildMainContentWindow();
            }
        }

        private void BuildSubTabBar()
        {
            var rowGo = new GameObject("CotW_SpheresSubTabBar", typeof(RectTransform));
            rowGo.transform.SetParent(transform, false);
            var rt = rowGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.16f, 0.855f);
            rt.anchorMax = new Vector2(0.84f, 0.905f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            subTabSelectedOverlays.Clear();
            subTabButtons.Clear();
            for (int i = 0; i < TabNames.Length; i++)
            {
                int tabIdx = i;
                GameObject btnGo = null;
                if (templates?.SubTabButtonTemplate != null)
                {
                    btnGo = Instantiate(templates.SubTabButtonTemplate, rowGo.transform, false);
                    btnGo.name = "SubTab_" + TabNames[i];
                    btnGo.SetActive(true);
                    btnGo.transform.localScale = Vector3.one;

                    foreach (var c in btnGo.GetComponents<Kingmaker.UI.MVVM._PCView.ServiceWindows.CharacterInfo.Menu.CharInfoMenuEntityView>())
                        DestroyImmediate(c);

                    var le = btnGo.GetComponent<LayoutElement>() ?? btnGo.AddComponent<LayoutElement>();
                    le.minHeight = 36f;
                    le.preferredHeight = 36f;
                    le.flexibleWidth = 1f;

                    var lbl = btnGo.GetComponentInChildren<TextMeshProUGUI>(true);
                    if (lbl != null)
                    {
                        lbl.text = TabNames[i];
                        lbl.enableAutoSizing = false;
                        lbl.fontStyle = FontStyles.Normal;
                        lbl.fontWeight = FontWeight.Regular;
                        lbl.fontSize = 15f;
                    }

                    var multiBtn = btnGo.GetComponent<OwlcatMultiButton>() ?? btnGo.GetComponentInChildren<OwlcatMultiButton>(true);
                    if (multiBtn != null)
                    {
                        multiBtn.OnLeftClick.RemoveAllListeners();
                        multiBtn.Interactable = true;
                        multiBtn.OnLeftClick.AddListener(() =>
                        {
                            Visit(tabIdx);
                        });
                        multiBtn.SetActiveLayer(i == activeTab ? "Selected" : "Normal");
                    }
                    else
                    {
                        var ob = btnGo.GetComponent<OwlcatButton>() ?? btnGo.GetComponentInChildren<OwlcatButton>(true) ?? btnGo.AddComponent<OwlcatButton>();
                        ob.OnLeftClick.RemoveAllListeners();
                        ob.Interactable = true;
                        ob.OnLeftClick.AddListener(() =>
                        {
                            Visit(tabIdx);
                        });
                    }

                    subTabSelectedOverlays.Add(null);
                    subTabButtons.Add(btnGo);
                }
                else
                {
                    btnGo = CreateNativeButton(rowGo.transform, TabNames[i], () =>
                    {
                        Visit(tabIdx);
                    }, width: 0f, height: 38f, selected: i == activeTab, interactable: true, flexW: 1f, out var glow);
                    subTabSelectedOverlays.Add(glow);
                    subTabButtons.Add(btnGo);
                }
            }
        }

        private void BuildMainContentWindow()
        {
            contentRoot = null;
            if (templates?.FeatureSelectorPrefab != null)
            {
                mainWindowGo = Instantiate(templates.FeatureSelectorPrefab, transform, false);
                mainWindowGo.name = "CotW_SpheresMainWindow";
                mainWindowGo.SetActive(true);

                var rt = mainWindowGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.06f, 0.140f);
                rt.anchorMax = new Vector2(0.94f, 0.845f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                var searchTr = mainWindowGo.transform.Find("FeatureSearchView")
                    ?? mainWindowGo.GetComponentInChildren<CharGenFeatureSearchPCView>(true)?.transform;
                if (searchTr != null) searchTr.gameObject.SetActive(false);

                foreach (var c in mainWindowGo.GetComponents<CharGenFeatureSelectorPCView>()) DestroyImmediate(c);
                foreach (var c in mainWindowGo.GetComponentsInChildren<CharGenFeatureSearchPCView>(true)) DestroyImmediate(c);
                foreach (var c in mainWindowGo.GetComponentsInChildren<VirtualListVertical>(true)) DestroyImmediate(c);
                foreach (var c in mainWindowGo.GetComponents<ContentSizeFitter>()) DestroyImmediate(c);
                foreach (var c in mainWindowGo.GetComponents<VerticalLayoutGroup>()) DestroyImmediate(c);
                foreach (var c in mainWindowGo.GetComponents<HorizontalLayoutGroup>()) DestroyImmediate(c);
                foreach (var c in mainWindowGo.GetComponents<GridLayoutGroup>()) DestroyImmediate(c);

                var headerTr = mainWindowGo.transform.Find("HeaderH2");
                if (headerTr != null)
                {
                    var hRt = headerTr.GetComponent<RectTransform>();
                    if (hRt != null)
                    {
                        hRt.anchorMin = new Vector2(0f, 1f);
                        hRt.anchorMax = new Vector2(1f, 1f);
                        hRt.pivot = new Vector2(0.5f, 1f);
                        hRt.anchoredPosition = new Vector2(0f, -6f);
                        hRt.sizeDelta = new Vector2(-48f, 44f);
                    }
                    var hLe = headerTr.GetComponent<LayoutElement>() ?? headerTr.gameObject.AddComponent<LayoutElement>();
                    hLe.minHeight = 44f;
                    hLe.preferredHeight = 44f;
                    hLe.flexibleHeight = 0f;
                }
                mainHeaderLabel = headerTr?.Find("Label")?.GetComponent<TextMeshProUGUI>();
                if (mainHeaderLabel != null)
                {
                    if (templates?.BodyFont != null) mainHeaderLabel.font = templates.BodyFont;
                    if (templates?.BodyFontMaterial != null) mainHeaderLabel.fontSharedMaterial = templates.BodyFontMaterial;
                    mainHeaderLabel.enableAutoSizing = false;
                    mainHeaderLabel.fontSize = 17f;
                    mainHeaderLabel.text = "魔域";
                }

                // Hide any leftover "Entities Not Found$" or empty-state labels from FeatureSelectorView
                foreach (var tmp in mainWindowGo.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    if (tmp != mainHeaderLabel && !tmp.transform.IsChildOf(mainWindowGo.transform.Find("StandardScrollView/Viewport/Content")))
                        tmp.gameObject.SetActive(false);
                }

                var oldScrollTr = mainWindowGo.transform.Find("StandardScrollView");
                if (oldScrollTr != null)
                    DestroyImmediate(oldScrollTr.gameObject);

                foreach (var cg in mainWindowGo.GetComponentsInChildren<CanvasGroup>(true))
                {
                    cg.alpha = 1f;
                    cg.interactable = true;
                    cg.blocksRaycasts = true;
                }

                var scrollGo = BuildScrollableContainer(mainWindowGo.transform, "NativeScrollView", out var vpRt, out contentRoot, out mainScrollRectExt, out mainScrollRect);
                var sRt = scrollGo.GetComponent<RectTransform>();
                sRt.anchorMin = Vector2.zero;
                sRt.anchorMax = Vector2.one;
                sRt.offsetMin = new Vector2(24f, 20f);
                sRt.offsetMax = new Vector2(-24f, -66f);
                ConfigureScrollView(scrollGo, vpRt, contentRoot, mainScrollRectExt, mainScrollRect);
            }

            if (contentRoot == null)
            {
                mainWindowGo = new GameObject("CotW_SpheresNativeMainWindow", typeof(RectTransform));
                mainWindowGo.transform.SetParent(transform, false);
                var rt = mainWindowGo.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.06f, 0.140f);
                rt.anchorMax = new Vector2(0.94f, 0.845f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                // Native parchment ribbon header bar at top of page
                var headerGo = new GameObject("HeaderBar", typeof(RectTransform), typeof(Image));
                headerGo.transform.SetParent(mainWindowGo.transform, false);
                var hRt = headerGo.GetComponent<RectTransform>();
                hRt.anchorMin = new Vector2(0f, 1f);
                hRt.anchorMax = new Vector2(1f, 1f);
                hRt.pivot = new Vector2(0.5f, 1f);
                hRt.anchoredPosition = new Vector2(0f, -4f);
                hRt.sizeDelta = new Vector2(0f, 40f);

                var hImg = headerGo.GetComponent<Image>();
                if (templates?.SectionHeaderSprite != null)
                {
                    hImg.sprite = templates.SectionHeaderSprite;
                    hImg.type = templates.SectionHeaderSprite.border != Vector4.zero ? Image.Type.Sliced : Image.Type.Simple;
                    hImg.color = templates.SectionHeaderColor;
                }
                else
                {
                    hImg.color = new Color(0.76f, 0.67f, 0.52f, 0.65f);
                }

                mainHeaderLabel = CreateText("Label", headerGo.transform, "魔域", 17, InkPrimary);
                mainHeaderLabel.alignment = TextAlignmentOptions.MidlineLeft;
                mainHeaderLabel.enableAutoSizing = false;
                var hlRt = mainHeaderLabel.rectTransform;
                hlRt.anchorMin = Vector2.zero;
                hlRt.anchorMax = Vector2.one;
                hlRt.offsetMin = new Vector2(16f, 0f);
                hlRt.offsetMax = new Vector2(-16f, 0f);

                // Scrollable body
                var scrollGo = BuildScrollableContainer(mainWindowGo.transform, "NativeScrollView", out var vpRt, out contentRoot, out mainScrollRectExt, out mainScrollRect);
                var sRt = scrollGo.GetComponent<RectTransform>();
                sRt.anchorMin = Vector2.zero;
                sRt.anchorMax = Vector2.one;
                sRt.offsetMin = new Vector2(0f, 4f);
                sRt.offsetMax = new Vector2(0f, -50f);
                ConfigureScrollView(scrollGo, vpRt, contentRoot, mainScrollRectExt, mainScrollRect, new RectOffset(8, 12, 8, 14));
            }
        }

        private GameObject BuildScrollableContainer(
            Transform parent,
            string name,
            out RectTransform vpRt,
            out RectTransform bodyRt,
            out ScrollRectExtended sreOut,
            out ScrollRect srOut)
        {
            sreOut = null;

            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            scrollGo.transform.SetParent(parent, false);
            var scrollImg = scrollGo.GetComponent<Image>();
            scrollImg.color = new Color(0f, 0f, 0f, 0f);
            scrollImg.raycastTarget = true;

            var sr = scrollGo.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.inertia = true;
            sr.decelerationRate = 0.135f;
            sr.scrollSensitivity = 42f;

            var vp = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
            vp.transform.SetParent(scrollGo.transform, false);
            var vpImg = vp.GetComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;

            vpRt = vp.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero;
            vpRt.offsetMax = new Vector2(-18f, 0f);

            var cg = new GameObject("Content", typeof(RectTransform));
            cg.transform.SetParent(vp.transform, false);
            bodyRt = cg.GetComponent<RectTransform>();

            // Clean parchment-toned vertical scrollbar
            var sbGo = new GameObject("ScrollbarVertical", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(scrollGo.transform, false);
            var sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = new Vector2(-2f, 0f);
            sbRt.sizeDelta = new Vector2(12f, -4f);

            var sbBg = sbGo.GetComponent<Image>();
            sbBg.color = new Color(0.28f, 0.21f, 0.14f, 0.45f);

            var slidingArea = new GameObject("Sliding Area", typeof(RectTransform));
            slidingArea.transform.SetParent(sbGo.transform, false);
            var saRt = slidingArea.GetComponent<RectTransform>();
            saRt.anchorMin = Vector2.zero;
            saRt.anchorMax = Vector2.one;
            saRt.offsetMin = new Vector2(1f, 2f);
            saRt.offsetMax = new Vector2(-1f, -2f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(slidingArea.transform, false);
            var handleRt = handleGo.GetComponent<RectTransform>();
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.color = new Color(0.62f, 0.45f, 0.22f, 0.92f);

            var scrollbar = sbGo.GetComponent<Scrollbar>();
            scrollbar.interactable = true;
            scrollbar.targetGraphic = handleImg;
            scrollbar.handleRect = handleRt;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            sr.viewport = vpRt;
            sr.content = bodyRt;
            sr.verticalScrollbar = scrollbar;
            sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            sr.verticalScrollbarSpacing = 4f;

            srOut = sr;
            return scrollGo;
        }

        private void OnDisable()
        {
            SpheresHotkeySettings.IsCapturingHotkey = false;
        }

        private void Update()
        {
            if (!gameObject.activeInHierarchy) return;

            if (SpheresHotkeySettings.IsCapturingHotkey)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    SpheresHotkeySettings.IsCapturingHotkey = false;
                    statusMessage = "已取消修改快捷键。";
                    RefreshHotkey();
                    return;
                }

                var keys = SpheresHotkeySettings.CapturableKeys;
                for (int i = 0; i < keys.Length; i++)
                {
                    var k = keys[i];
                    if (!Input.GetKeyDown(k)) continue;
                    bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                    bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                    bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    SpheresHotkeySettings.IsCapturingHotkey = false;
                    SpheresHotkeySettings.Set(k, ctrl, alt, shift);
                    statusMessage = $"魔域快捷键已修改为：{SpheresHotkeySettings.FormatHotkey()}（立即生效并已保存）";
                    RefreshHotkey();
                    return;
                }
                return;
            }

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) < 0.001f) return;

            if (bench != null && bench.gameObject.activeSelf) return; // each pane handles its own wheel
            var targetSre = mainScrollRectExt;
            var targetSr = mainScrollRect;
            RectTransform vp = targetSre != null ? targetSre.viewport : targetSr?.viewport;
            RectTransform content = targetSre != null ? targetSre.content : targetSr?.content;
            if (vp == null || content == null) return;

            float contentH = content.rect.height;
            float vpH = vp.rect.height;
            if (contentH <= vpH + 1f) return;

            var canvas = GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.RectangleContainsScreenPoint(vp, Input.mousePosition, cam))
                return;

            float scrollable = contentH - vpH;
            float deltaNorm = (wheel * 54f) / scrollable;
            if (targetSre != null)
                targetSre.verticalNormalizedPosition = Mathf.Clamp01(targetSre.verticalNormalizedPosition + deltaNorm);
            else if (targetSr != null)
                targetSr.verticalNormalizedPosition = Mathf.Clamp01(targetSr.verticalNormalizedPosition + deltaNorm);
        }

        private static void ConfigureScrollView(
            GameObject scrollGo,
            RectTransform vpRt,
            RectTransform bodyRt,
            ScrollRectExtended sre,
            ScrollRect sr,
            RectOffset padding = null)
        {
            if (scrollGo == null || bodyRt == null) return;

            foreach (var scrollCsf in scrollGo.GetComponents<ContentSizeFitter>()) DestroyImmediate(scrollCsf);

            var scrollImg = scrollGo.GetComponent<Image>() ?? scrollGo.AddComponent<Image>();
            if (scrollImg.sprite == null)
                scrollImg.color = new Color(0f, 0f, 0f, 0f);
            scrollImg.raycastTarget = true;

            var cg = scrollGo.GetComponent<CanvasGroup>();
            if (cg != null)
            {
                cg.interactable = true;
                cg.blocksRaycasts = true;
            }

            if (vpRt != null)
            {
                vpRt.gameObject.SetActive(true);
                vpRt.anchorMin = Vector2.zero;
                vpRt.anchorMax = Vector2.one;
                bool hasSb = (sre != null && sre.verticalScrollbar != null) || (sr != null && sr.verticalScrollbar != null);
                vpRt.offsetMin = new Vector2(2f, 2f);
                vpRt.offsetMax = new Vector2(hasSb ? -20f : -2f, -2f);
                foreach (var vpVlg in vpRt.GetComponents<VerticalLayoutGroup>()) DestroyImmediate(vpVlg);
                foreach (var vpGlg in vpRt.GetComponents<GridLayoutGroup>()) DestroyImmediate(vpGlg);
                foreach (var vpCsf in vpRt.GetComponents<ContentSizeFitter>()) DestroyImmediate(vpCsf);

                bool hasMask = vpRt.GetComponent<Mask>() != null;
                if (!hasMask && vpRt.GetComponent<RectMask2D>() == null)
                    vpRt.gameObject.AddComponent<RectMask2D>();
                var vpImg = vpRt.GetComponent<Image>();
                if (vpImg == null && !hasMask)
                {
                    vpImg = vpRt.gameObject.AddComponent<Image>();
                    vpImg.color = new Color(0f, 0f, 0f, 0f);
                }
                if (vpImg != null)
                    vpImg.raycastTarget = true;
            }

            bodyRt.gameObject.SetActive(true);
            bodyRt.anchorMin = new Vector2(0f, 1f);
            bodyRt.anchorMax = new Vector2(1f, 1f);
            bodyRt.pivot = new Vector2(0.5f, 1f);
            bodyRt.offsetMin = Vector2.zero;
            bodyRt.offsetMax = Vector2.zero;
            bodyRt.anchoredPosition = Vector2.zero;

            var vlg = bodyRt.GetComponent<VerticalLayoutGroup>() ?? bodyRt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.enabled = true;
            vlg.padding = padding ?? new RectOffset(16, 16, 12, 16);
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = bodyRt.GetComponent<ContentSizeFitter>() ?? bodyRt.gameObject.AddComponent<ContentSizeFitter>();
            csf.enabled = true;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            if (sre != null)
            {
                sre.enabled = true;
                sre.horizontal = false;
                sre.vertical = true;
                sre.isDraggable = true;
                sre.movementType = ScrollRectExtended.MovementType.Clamped;
                sre.verticalScrollbarVisibility = ScrollRectExtended.ScrollbarVisibility.Permanent;
                if (sre.scrollSensitivity < 20f) sre.scrollSensitivity = 36f;
                if (vpRt != null) sre.viewport = vpRt;
                sre.content = bodyRt;
                if (sre.verticalScrollbar != null)
                {
                    sre.verticalScrollbar.interactable = true;
                    sre.verticalScrollbar.gameObject.SetActive(true);
                }
            }
            if (sr != null)
            {
                sr.enabled = true;
                sr.horizontal = false;
                sr.vertical = true;
                sr.movementType = ScrollRect.MovementType.Clamped;
                if (sr.scrollSensitivity < 20f) sr.scrollSensitivity = 36f;
                if (vpRt != null) sr.viewport = vpRt;
                sr.content = bodyRt;
                if (sr.verticalScrollbar != null)
                    sr.verticalScrollbar.gameObject.SetActive(true);
            }
        }

        private void BuildStatusFooter()
        {
            var statusGo = new GameObject("CotW_SpheresStatusFooter", typeof(RectTransform));
            statusGo.transform.SetParent(transform, false);
            var rt = statusGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.06f, 0.114f);
            rt.anchorMax = new Vector2(0.94f, 0.138f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            statusText = CreateText("StatusText", statusGo.transform, "", 14, InkAccent);
            statusText.alignment = TextAlignmentOptions.Center;
            var srt = statusText.rectTransform;
            srt.anchorMin = Vector2.zero;
            srt.anchorMax = Vector2.one;
            srt.offsetMin = Vector2.zero;
            srt.offsetMax = Vector2.zero;
        }

        internal void ShowAndRefresh()
        {
            gameObject.SetActive(true);
            EnsureLazyTemplates();
            Refresh(resetScroll: true);
        }

        internal void SelectWorkbenchTab()
        {
            activeTab = 2;
            SpheresHotkeySettings.IsCapturingHotkey = false;
        }

        internal void HidePage()
        {
            SpheresHotkeySettings.IsCapturingHotkey = false;
            HideWorkbench();
            gameObject.SetActive(false);
        }

        internal void Refresh(bool resetScroll = false)
        {
            if (contentRoot == null) return;

            for (int i = 0; i < subTabSelectedOverlays.Count; i++)
            {
                if (subTabSelectedOverlays[i] != null)
                    subTabSelectedOverlays[i].SetActive(i == activeTab);
            }
            for (int i = 0; i < subTabButtons.Count; i++)
            {
                if (subTabButtons[i] == null) continue;
                var multiBtn = subTabButtons[i].GetComponent<OwlcatMultiButton>() ?? subTabButtons[i].GetComponentInChildren<OwlcatMultiButton>(true);
                if (multiBtn != null)
                {
                    multiBtn.Interactable = true;
                    multiBtn.SetActiveLayer(i == activeTab ? "Selected" : "Normal");
                }
                else
                {
                    UpdateButtonVisual(subTabButtons[i], i == activeTab, true);
                }
            }

            ClearChildren(contentRoot);

            var unit = GetSelectedSphereUnit();
            if (activeTab != 0 || benchUnit != unit) SpheresHotkeySettings.IsCapturingHotkey = false;
            mainWindowGo.SetActive(unit == null);
            if (unit == null)
            {
                HideWorkbench();
                if (mainHeaderLabel != null) mainHeaderLabel.text = $"魔域 ({SpheresHotkeySettings.FormatHotkey()})  —  未选中域法师";
                if (statusText != null) statusText.text = statusMessage ?? "";
                AddNativeInfoCard("未选中域法师",
                    "当前未选中具备「魔域施法」能力的角色。\n请在队伍头像栏切换到咒术使（Incanter）或其他域法师。");
                AddHotkeySettingsSection();
                ForceRebuild();
                return;
            }

            var part = unit.Ensure<UnitPartSpheres>();
            part.EnsurePresets();
            if (activeTab == 2) BuildWorkbenchTab(unit, part);
            else BuildFolio(unit, part);
        }

        private void ForceRebuild(bool resetScroll = false)
        {
            if (mainScrollRectExt != null && mainScrollRectExt.viewport != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(mainScrollRectExt.viewport);
            if (mainScrollRect != null && mainScrollRect.viewport != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(mainScrollRect.viewport);
            if (contentRoot != null) LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);
            Canvas.ForceUpdateCanvases();
            if (mainScrollRectExt != null) mainScrollRectExt.Rebuild(CanvasUpdate.PostLayout);
            if (resetScroll)
            {
                if (mainScrollRectExt != null) mainScrollRectExt.verticalNormalizedPosition = 1f;
                if (mainScrollRect != null) mainScrollRect.verticalNormalizedPosition = 1f;
            }
        }

        private static UnitEntityData GetSelectedSphereUnit()
        {
            try
            {
                var prop = Game.Instance?.SelectionCharacter?.SelectedUnit;
                var unit = prop != null ? prop.Value.Value : null;
                if (unit?.Descriptor == null) return null;
                if (!SpheresRules.IsSpherecaster(unit.Descriptor)) return null;
                return unit;
            }
            catch
            {
                return null;
            }
        }

        private void AddHotkeySettingsSection()
        {
            AddSectionHeader("界面与快捷键设置");
            string hotkeyText = SpheresHotkeySettings.FormatHotkey();
            string desc = SpheresHotkeySettings.IsCapturingHotkey
                ? "请按下新的快捷键组合（支持 Ctrl / Alt / Shift + 主键，按 Esc 取消）..."
                : $"当前快捷键：{hotkeyText}    |    用于在游戏内快速开关魔域界面，修改后立即生效并自动保存。";

            var card = AddNativeActionCard("魔域界面快捷键", desc, null, null);
            CreateNativeButton(card.ActionParent,
                SpheresHotkeySettings.IsCapturingHotkey ? "等待按键..." : "修改快捷键",
                () =>
                {
                    SpheresHotkeySettings.IsCapturingHotkey = !SpheresHotkeySettings.IsCapturingHotkey;
                    statusMessage = SpheresHotkeySettings.IsCapturingHotkey
                        ? "请按下新的快捷键组合（可搭配 Ctrl / Alt / Shift，按 Esc 取消）"
                        : "已取消修改快捷键。";
                    Refresh();
                },
                width: 112f,
                height: 32f,
                selected: SpheresHotkeySettings.IsCapturingHotkey);

            CreateNativeButton(card.ActionParent,
                "恢复默认 (P)",
                () =>
                {
                    SpheresHotkeySettings.IsCapturingHotkey = false;
                    SpheresHotkeySettings.ResetToDefault();
                    statusMessage = "已恢复默认快捷键：P";
                    Refresh();
                },
                width: 112f,
                height: 32f,
                interactable: !SpheresHotkeySettings.IsDefault || SpheresHotkeySettings.IsCapturingHotkey);
        }

    }
}
