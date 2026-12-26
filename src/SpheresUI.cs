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
    internal static class SpheresUI
    {
        internal const ServiceWindowsType SpheresWindowType = (ServiceWindowsType)51;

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

    // Drag-and-drop payload & handlers for the Metamagic-style customization modal
    internal sealed class SphereTalentDragItem : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        internal string Category; // "Template", "Group:<id>", "Flag:<id>"
        internal string ValueId;
        internal string DisplayTitle;
        internal Action<SphereTalentDragItem> OnQuickClick;
        internal Canvas RootCanvas;

        private GameObject dragGhost;
        private bool dragged;

        public void OnBeginDrag(PointerEventData eventData)
        {
            dragged = true;
            if (RootCanvas == null) RootCanvas = GetComponentInParent<Canvas>();
            if (RootCanvas == null) return;

            dragGhost = new GameObject("CotW_TalentDragGhost", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            dragGhost.transform.SetParent(RootCanvas.transform, false);
            var rt = dragGhost.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(190f, 36f);
            rt.position = eventData.position;

            var img = dragGhost.GetComponent<Image>();
            img.color = new Color(0.22f, 0.16f, 0.10f, 0.94f);
            img.raycastTarget = false;

            var cg = dragGhost.GetComponent<CanvasGroup>();
            cg.blocksRaycasts = false;

            var txtGo = new GameObject("Text", typeof(RectTransform));
            txtGo.transform.SetParent(dragGhost.transform, false);
            var txtRt = txtGo.GetComponent<RectTransform>();
            txtRt.anchorMin = Vector2.zero;
            txtRt.anchorMax = Vector2.one;
            txtRt.offsetMin = new Vector2(6f, 2f);
            txtRt.offsetMax = new Vector2(-6f, -2f);
            var tmp = txtGo.AddComponent<TextMeshProUGUI>();
            tmp.text = DisplayTitle ?? ValueId;
            tmp.fontSize = 13f;
            tmp.color = new Color(0.95f, 0.83f, 0.50f, 1f);
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.raycastTarget = false;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (dragGhost != null)
                dragGhost.transform.position = eventData.position;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (dragGhost != null)
            {
                Destroy(dragGhost);
                dragGhost = null;
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (dragged)
            {
                dragged = false;
                return;
            }
            OnQuickClick?.Invoke(this);
        }
    }

    internal sealed class SphereTalentHoverPreview : MonoBehaviour, IPointerEnterHandler
    {
        internal Action OnHover;

        public void OnPointerEnter(PointerEventData eventData)
        {
            OnHover?.Invoke();
        }
    }

    internal sealed class SphereTalentDropSlot : MonoBehaviour, IDropHandler, IPointerClickHandler
    {
        internal int SlotIndex;
        internal Action<int, SphereTalentDragItem> OnDropItem;
        internal Action<int> OnClickSlot;

        public void OnDrop(PointerEventData eventData)
        {
            var item = eventData?.pointerDrag?.GetComponent<SphereTalentDragItem>();
            if (item != null)
                OnDropItem?.Invoke(SlotIndex, item);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            OnClickSlot?.Invoke(SlotIndex);
        }
    }

    internal sealed class SphereModalSlotEntry
    {
        internal string Category;
        internal string ValueId;
        internal string Title;
        internal string Subtitle;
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

        // Modal window + pinned footer
        private GameObject modalOverlay;
        private GameObject modalWindowGo;
        private TextMeshProUGUI modalHeaderLabel;
        private RectTransform modalBodyRoot;
        private RectTransform modalFooterRoot;
        private ScrollRectExtended modalScrollRectExt;
        private ScrollRect modalScrollRect;
        private TMP_InputField modalNameInput;

        private TextMeshProUGUI statusText;

        private int activeTab; // 0 = 总览与准备, 1 = 魔道源流, 2 = 能力工作台
        private string statusMessage = "";

        // Modal editing state
        private bool modalOpen;
        private ISphereWorkbenchProvider modalProvider;
        private SphereAbilityRecipe modalRecipe;
        private RegisteredSphereSpell modalEditingEntry;
        private string modalDraftName = "自定义破坏轰击";
        private int modalDraftCircle = 1;
        private readonly SphereModalSlotEntry[] modalSlots = new SphereModalSlotEntry[10];
        private readonly HashSet<string> modalExplicitSlots = new HashSet<string>(StringComparer.Ordinal);
        private string modalExpandedGroupId;
        private string modalDetailTitle;
        private string modalDetailDesc;
        private Sprite modalDetailIcon;
        private TextMeshProUGUI modalDetailTitleTmp;
        private TextMeshProUGUI modalDetailDescTmp;
        private Image modalDetailIconImg;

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
            BuildModalShell();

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
                if (modalOverlay != null) Destroy(modalOverlay);
                BuildModalShell();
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
                        lbl.fontSize = 15f;
                    }

                    var multiBtn = btnGo.GetComponent<OwlcatMultiButton>() ?? btnGo.GetComponentInChildren<OwlcatMultiButton>(true);
                    if (multiBtn != null)
                    {
                        multiBtn.OnLeftClick.RemoveAllListeners();
                        multiBtn.Interactable = true;
                        multiBtn.OnLeftClick.AddListener(() =>
                        {
                            activeTab = tabIdx;
                            statusMessage = "";
                            Refresh(resetScroll: true);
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
                            activeTab = tabIdx;
                            statusMessage = "";
                            Refresh(resetScroll: true);
                        });
                    }

                    subTabSelectedOverlays.Add(null);
                    subTabButtons.Add(btnGo);
                }
                else
                {
                    btnGo = CreateNativeButton(rowGo.transform, TabNames[i], () =>
                    {
                        activeTab = tabIdx;
                        statusMessage = "";
                        Refresh(resetScroll: true);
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

                mainHeaderLabel = CreateText("Label", headerGo.transform, "魔域", 17, InkPrimary, FontStyles.Bold);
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
                    Refresh();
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
                    Refresh();
                    return;
                }
                return;
            }

            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) < 0.001f) return;

            var targetSre = modalOpen ? modalScrollRectExt : mainScrollRectExt;
            var targetSr = modalOpen ? modalScrollRect : mainScrollRect;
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

            statusText = CreateText("StatusText", statusGo.transform, "", 14, InkAccent, FontStyles.Bold);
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

        internal void HidePage()
        {
            SpheresHotkeySettings.IsCapturingHotkey = false;
            CloseModal();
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
            if (unit == null)
            {
                CloseModal();
                if (mainHeaderLabel != null) mainHeaderLabel.text = $"魔域 ({SpheresHotkeySettings.FormatHotkey()})  —  未选中域法师";
                if (statusText != null) statusText.text = statusMessage ?? "";
                AddNativeInfoCard("未选中域法师",
                    "当前未选中具备「魔域施法」能力的角色。\n请在队伍头像栏切换到咒术使（Incanter）或其他域法师。");
                AddHotkeySettingsSection();
                ForceRebuild();
                return;
            }

            var desc = unit.Descriptor;
            var part = unit.Ensure<UnitPartSpheres>();
            part.EnsurePresets();

            int baseCl = SpheresRules.GetBaseCasterLevel(desc);
            int msb = SpheresRules.GetMSB(desc);
            int msd = SpheresRules.GetMSD(desc);
            int spCur = SpheresRules.GetCurrentSpellPoints(desc);
            int spMax = SpheresRules.GetSpellPoolMax(desc);

            if (mainHeaderLabel != null)
            {
                mainHeaderLabel.text =
                    $"{unit.CharacterName}   |   CL: {baseCl}   |   MSB: +{msb}   |   MSD: {msd}   |   魔力池: {spCur}/{spMax}";
            }

            if (activeTab == 0) BuildOverviewTab(unit, part);
            else if (activeTab == 1) BuildTraditionTab(unit, part);
            else BuildWorkbenchTab(unit, part);

            if (modalOpen)
                RefreshModalContent(unit);

            if (statusText != null) statusText.text = statusMessage ?? "";
            ForceRebuild(resetScroll: resetScroll);
        }

        private void ForceRebuild(bool resetScroll = false)
        {
            if (mainScrollRectExt != null && mainScrollRectExt.viewport != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(mainScrollRectExt.viewport);
            if (mainScrollRect != null && mainScrollRect.viewport != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(mainScrollRect.viewport);
            if (contentRoot != null) LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);
            if (modalScrollRectExt != null && modalScrollRectExt.viewport != null && modalOpen)
                LayoutRebuilder.ForceRebuildLayoutImmediate(modalScrollRectExt.viewport);
            if (modalScrollRect != null && modalScrollRect.viewport != null && modalOpen)
                LayoutRebuilder.ForceRebuildLayoutImmediate(modalScrollRect.viewport);
            if (modalBodyRoot != null && modalOpen) LayoutRebuilder.ForceRebuildLayoutImmediate(modalBodyRoot);
            Canvas.ForceUpdateCanvases();
            if (mainScrollRectExt != null) mainScrollRectExt.Rebuild(CanvasUpdate.PostLayout);
            if (modalScrollRectExt != null && modalOpen) modalScrollRectExt.Rebuild(CanvasUpdate.PostLayout);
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

        // ---------- Tab 0: Overview & Prepared SP Allocation ----------
        private void BuildOverviewTab(UnitEntityData unit, UnitPartSpheres part)
        {
            var desc = unit.Descriptor;
            int totalLv = SpheresRules.GetTotalSphereClassLevel(desc);
            int baseCl = SpheresRules.GetBaseCasterLevel(desc);
            int msb = SpheresRules.GetMSB(desc);
            int msd = SpheresRules.GetMSD(desc);
            int cam = SpheresRules.GetCastingModifier(desc);
            int spCur = SpheresRules.GetCurrentSpellPoints(desc);
            int spMax = SpheresRules.GetSpellPoolMax(desc);

            string camName = part.CastingAbility == StatType.Intelligence ? "智力"
                           : part.CastingAbility == StatType.Wisdom ? "感知" : "魅力";
            var castType = part.GetCastingType();
            string castTypeName = castType == SphereCastingType.Arcane ? "奥术"
                                : castType == SphereCastingType.Divine ? "神术" : "异能";

            AddSectionHeader("基础施法数值");
            AddNativeInfoCard("施法核心属性与魔力池",
                $"• 魔道源流：{(part.TraditionLocked ? "已锁定" : "未锁定（请在「魔道源流」页确认；锁定前无法施法且无魔力点）")}  |  {castTypeName}  |  {(part.IsPreparedCaster ? "准备施法" : "自发施法")}\n" +
                $"• 施法主属性（CAM）：{camName}（调整值 {(cam >= 0 ? "+" + cam : cam.ToString())}）\n" +
                $"• 域法职业总等级：{totalLv}    基础施法者等级（CL）：{baseCl}\n" +
                $"• 魔术加值（MSB）：+{msb}    魔术防御（MSD）：{msd}\n" +
                $"• 魔力池（Spell Pool）：{spCur} / {spMax}\n" +
                "• 魔域天赋：在角色升级与「额外魔域天赋」专长界面直接选取；已学天赋会自动出现在能力工作台弹窗中。");

            AddSectionHeader("已掌握魔域与天赋");
            bool hasAnySphere = false;
            if (SpheresCore.HasDestructionSphere(desc))
            {
                hasAnySphere = true;
                int destCl = SpheresRules.GetSphereCasterLevel(desc, SphereIds.Destruction);
                int dc = SpheresRules.GetSphereDC(desc, SphereIds.Destruction);
                var learned = new List<string>();
                foreach (var typeId in SphereDestruction.BlastTypes)
                {
                    if (typeId != "Bludgeoning" && SphereDestruction.HasBlastType(desc, typeId))
                        learned.Add(SphereDestruction.BlastTypeLabel(typeId));
                }
                if (SphereDestruction.SculptBlastTalent != null && unit.HasFact(SphereDestruction.SculptBlastTalent)) learned.Add("雕刻轰击");
                if (SphereDestruction.ExplosiveOrbTalent != null && unit.HasFact(SphereDestruction.ExplosiveOrbTalent)) learned.Add("爆裂球体");
                if (SphereDestruction.ExtendedRangeTalent != null && unit.HasFact(SphereDestruction.ExtendedRangeTalent))
                {
                    int r = unit.GetFact(SphereDestruction.ExtendedRangeTalent)?.GetRank() ?? 1;
                    learned.Add($"轰击及远×{r}");
                }
                if (SphereDestruction.GatherEnergyTalent != null && unit.HasFact(SphereDestruction.GatherEnergyTalent)) learned.Add("聚集能量");
                if (SphereDestruction.AdmixtureTalent != null && unit.HasFact(SphereDestruction.AdmixtureTalent)) learned.Add("混合轰击");

                AddNativeInfoCard($"破坏魔域（Destruction） — CL {destCl} / 豁免 DC {dc}",
                    "已学破坏天赋：" + (learned.Count > 0 ? string.Join("、", learned) : "无（仅基础破坏轰击）"),
                    SphereDestruction.BlastParent?.Icon);
            }
            if (SpheresCore.HasEnhancementSphere(desc))
            {
                hasAnySphere = true;
                int enhCl = SpheresRules.GetSphereCasterLevel(desc, SphereIds.Enhancement);
                int enhDc = SpheresRules.GetSphereDC(desc, SphereIds.Enhancement);
                var learned = new List<string>();
                if (SphereEnhancement.MassTalent != null && unit.HasFact(SphereEnhancement.MassTalent)) learned.Add("群体附魔");
                if (SphereEnhancement.GreaterTalent != null && unit.HasFact(SphereEnhancement.GreaterTalent)) learned.Add("高等附魔");
                if (SphereEnhancement.DualTalent != null && unit.HasFact(SphereEnhancement.DualTalent)) learned.Add("双重附魔");
                if (SphereEnhancement.DeepTalent != null && unit.HasFact(SphereEnhancement.DeepTalent)) learned.Add("深度附魔");
                if (SphereEnhancement.AlterMovementTalent != null && unit.HasFact(SphereEnhancement.AlterMovementTalent)) learned.Add("变速结附");
                if (SphereEnhancement.MentalTalent != null && unit.HasFact(SphereEnhancement.MentalTalent)) learned.Add("强化精神");
                if (SphereEnhancement.PhysicalTalent != null && unit.HasFact(SphereEnhancement.PhysicalTalent)) learned.Add("强化肉体");

                AddNativeInfoCard($"附魔魔域（Enhancement） — CL {enhCl} / 豁免 DC {enhDc}",
                    "已学附魔天赋：" + (learned.Count > 0 ? string.Join("、", learned) : "无（仅强化装备）"),
                    SphereEnhancement.EnhanceParent?.Icon);
            }
            if (SpheresCore.HasCreationSphere(desc))
            {
                hasAnySphere = true;
                int creCl = SpheresRules.GetSphereCasterLevel(desc, SphereIds.Creation);
                int maxVol = SphereCreation.GetMaxVolumeQuarters(desc, SphereCreation.MatWood, larger: false);
                var learned = new List<string>();
                if (SphereCreation.LargerCreationTalent != null && unit.HasFact(SphereCreation.LargerCreationTalent)) learned.Add("扩大创造");
                if (SphereCreation.LengthenedCreationTalent != null && unit.HasFact(SphereCreation.LengthenedCreationTalent)) learned.Add("延长创造");
                if (SphereCreation.DistantCreationTalent != null && unit.HasFact(SphereCreation.DistantCreationTalent))
                {
                    int r = unit.GetFact(SphereCreation.DistantCreationTalent)?.GetRank() ?? 1;
                    learned.Add($"增距创造×{r}");
                }
                if (SphereCreation.ExpandedMaterialsTalent != null && unit.HasFact(SphereCreation.ExpandedMaterialsTalent)) learned.Add("扩展材质");
                if (SphereCreation.ForceObjectTalent != null && unit.HasFact(SphereCreation.ForceObjectTalent)) learned.Add("力场造物");
                if (SphereCreation.MythicalMaterialTalent != null && unit.HasFact(SphereCreation.MythicalMaterialTalent)) learned.Add("神话材质造师");
                if (SphereCreation.CreatedMomentumTalent != null && unit.HasFact(SphereCreation.CreatedMomentumTalent)) learned.Add("造势动量");
                if (SphereCreation.DividedCreationTalent != null && unit.HasFact(SphereCreation.DividedCreationTalent)) learned.Add("分离创造");
                if (SphereCreation.AcidicCreationTalent != null && unit.HasFact(SphereCreation.AcidicCreationTalent)) learned.Add("强酸创造");
                if (SphereCreation.PlasmaProductionTalent != null && unit.HasFact(SphereCreation.PlasmaProductionTalent)) learned.Add("等离子体制造");
                if (SphereCreation.GaseousGenerationTalent != null && unit.HasFact(SphereCreation.GaseousGenerationTalent)) learned.Add("气体生成");
                if (SphereCreation.PotentAlterationTalent != null && unit.HasFact(SphereCreation.PotentAlterationTalent)) learned.Add("强效变化");
                if (SphereCreation.ChangeMaterialTalent != null && unit.HasFact(SphereCreation.ChangeMaterialTalent)) learned.Add("变更材质");
                if (SphereCreation.ForgeTalent != null && unit.HasFact(SphereCreation.ForgeTalent)) learned.Add("塑形");
                if (SphereCreation.AlteringBurstTalent != null && unit.HasFact(SphereCreation.AlteringBurstTalent)) learned.Add("改变爆发");
                if (SphereCreation.MagnifyMinimizeTalent != null && unit.HasFact(SphereCreation.MagnifyMinimizeTalent)) learned.Add("放大/缩小");
                if (SphereCreation.FleshcraftTalent != null && unit.HasFact(SphereCreation.FleshcraftTalent)) learned.Add("血肉塑造");
                if (SphereCreation.MaterialBodyTalent != null && unit.HasFact(SphereCreation.MaterialBodyTalent)) learned.Add("物质躯体");

                AddNativeInfoCard($"创造魔域（Creation） — CL {creCl} / 体积上限 {maxVol / 4f:0.##} 小型物体",
                    "已学创造天赋：" + (learned.Count > 0 ? string.Join("、", learned) : "无（仅基础创造）"),
                    SphereCreation.CreateParent?.Icon);
            }
            if (SpheresCore.HasProtectionSphere(desc))
            {
                hasAnySphere = true;
                int proCl = SpheresRules.GetSphereCasterLevel(desc, SphereIds.Protection);
                int proDc = SpheresRules.GetSphereDC(desc, SphereIds.Protection);
                var learned = new List<string>();
                if (SphereProtection.DistantProtectionTalent != null && unit.HasFact(SphereProtection.DistantProtectionTalent))
                {
                    int r = unit.GetFact(SphereProtection.DistantProtectionTalent)?.GetRank() ?? 1;
                    learned.Add($"增距守护×{r}");
                }
                if (SphereProtection.InstantGuardTalent != null && unit.HasFact(SphereProtection.InstantGuardTalent)) learned.Add("迅捷护卫");
                if (SphereProtection.MassAegisTalent != null && unit.HasFact(SphereProtection.MassAegisTalent)) learned.Add("群体护符");
                if (SphereProtection.AblatingTalent != null && unit.HasFact(SphereProtection.AblatingTalent)) learned.Add("侵蚀");
                if (SphereProtection.ArmoredMagicTalent != null && unit.HasFact(SphereProtection.ArmoredMagicTalent)) learned.Add("装甲魔法");
                if (SphereProtection.BreathlessTalent != null && unit.HasFact(SphereProtection.BreathlessTalent)) learned.Add("屏息");
                if (SphereProtection.DeathlessTalent != null && unit.HasFact(SphereProtection.DeathlessTalent)) learned.Add("防死");
                if (SphereProtection.EnergyResistanceTalent != null && unit.HasFact(SphereProtection.EnergyResistanceTalent)) learned.Add("能量抗力");

                AddNativeInfoCard($"守护魔域（Protection） — CL {proCl} / 豁免 DC {proDc}",
                    "已学守护天赋：" + (learned.Count > 0 ? string.Join("、", learned) : "无（仅基础偏转护符）"),
                    SphereProtection.AegisParent?.Icon);
            }
            if (!hasAnySphere)
            {
                AddNativeInfoCard("尚未掌握魔域", "请在角色升级或专长选择中学习基础魔域天赋。");
            }

            if (part.TraditionLocked && part.IsPreparedCaster)
            {
                part.EnsurePendingAllocations();
                int totalAlloc = part.GetTotalAllocated();
                int totalPending = part.GetTotalPendingAllocated();
                int pendingUnallocated = Math.Max(0, spMax - totalPending);
                bool hasPending = part.HasPendingAllocationChanges();

                AddSectionHeader("准备魔法魔力点分配（Prepared Caster）");
                string allocSummary =
                    $"休息后须将魔力点分配至各魔域；当天用于某魔域的魔力点不能超过当前生效的分配数量。\n" +
                    $"总魔力池：{spCur} / {spMax}    当前生效：{totalAlloc} / {spMax}    休息后待生效：{totalPending} / {spMax}（可分配余量：{pendingUnallocated}）";
                if (hasPending)
                    allocSummary += "\n<color=#6E3C14>提示：已修改待分配方案，须在休息后才会应用新的魔力点分配。</color>";
                AddNativeInfoCard("魔力池分配总览", allocSummary);

                foreach (var sphereId in SphereIds.AllSpheres)
                {
                    string sid = sphereId;
                    int alloc = part.GetAllocated(sid);
                    int spent = part.GetSpent(sid);
                    int remain = part.GetRemainingPrepared(sid);
                    int pending = part.GetPendingAllocated(sid);

                    string pendingTag = pending != alloc ? $"   |   休息后: {pending}" : $"   |   下轮: {pending}";
                    var card = AddNativeActionCard(
                        SphereIds.DisplayName(sid),
                        $"今日已分配: {alloc}   |   已用: {spent}   |   剩余: {remain}{pendingTag}",
                        null,
                        null);

                    CreateNativeButton(card.ActionParent, "-1", () =>
                    {
                        if (pending > 0) { part.SetPendingAllocation(sid, pending - 1, spMax); Refresh(); }
                    }, width: 64f, height: 32f, interactable: pending > 0);

                    CreateNativeButton(card.ActionParent, "+1", () =>
                    {
                        if (pendingUnallocated > 0) { part.SetPendingAllocation(sid, pending + 1, spMax); Refresh(); }
                    }, width: 64f, height: 32f, interactable: pendingUnallocated > 0);

                    CreateNativeButton(card.ActionParent, "全满", () =>
                    {
                        if (pendingUnallocated > 0) { part.SetPendingAllocation(sid, pending + pendingUnallocated, spMax); Refresh(); }
                    }, width: 76f, height: 32f, interactable: pendingUnallocated > 0);
                }
            }

            AddHotkeySettingsSection();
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

        // ---------- Tab 1: Casting Tradition (Drawbacks & Boons) ----------
        private void BuildTraditionTab(UnitEntityData unit, UnitPartSpheres part)
        {
            var desc = unit.Descriptor;
            int totalLv = SpheresRules.GetTotalSphereClassLevel(desc);
            int drawbacks = part.GetDrawbackCount();
            int boons = part.GetBoonCount();
            int requiredDrawbacks = boons * 2;
            int unspent = part.GetUnspentDrawbackCount();
            int bonusSp = SpheresRules.GetUnspentDrawbackPoolBonus(unspent, totalLv);
            int previewSp = SpheresRules.GetPreviewSpellPoolMax(desc);
            bool valid = drawbacks >= requiredDrawbacks;
            bool editable = !part.TraditionLocked;

            AddSectionHeader("自定义魔道源流（优势与缺陷）");
            string summaryBody =
                $"规则：每取得 1 项「优势」须消耗 2 项「通用缺陷」；未用于交换优势的缺陷按等级表提供额外魔力点。\n" +
                $"当前统计：通用缺陷 {drawbacks} 项 | 优势 {boons} 项（需 {requiredDrawbacks} 项缺陷）| 剩余未兑换缺陷 {unspent} 项 → 额外魔力点 +{bonusSp}（预计总魔力池：{previewSp}）";
            if (!valid)
                summaryBody += "\n<color=#8B1E14>注意：当前通用缺陷不足以支付所选优势，请勾选更多缺陷或取消部分优势后再锁定。</color>";
            if (part.TraditionLocked)
                summaryBody += "\n<color=#6E3C14>状态：当前魔道源流已锁定（洗点时可重新构筑）。</color>";
            else
                summaryBody += "\n<color=#8B1E14>提示：锁定魔道源流前无法施放魔域能力，且魔力池为 0；请配置完成后点击下方「确认并锁定魔道源流」。</color>";
            AddNativeInfoCard("源流总览", summaryBody);

            AddSectionHeader("1. 施法主属性（CAM）与施法类型");
            var camRow = CreateRow(contentRoot, 40f, 10f);
            CreateNativeButton(camRow.transform, "智力 (INT)", () => { part.CastingAbility = StatType.Intelligence; Refresh(); },
                height: 36f, selected: part.CastingAbility == StatType.Intelligence, interactable: editable, flexW: 1f);
            CreateNativeButton(camRow.transform, "感知 (WIS)", () => { part.CastingAbility = StatType.Wisdom; Refresh(); },
                height: 36f, selected: part.CastingAbility == StatType.Wisdom, interactable: editable, flexW: 1f);
            CreateNativeButton(camRow.transform, "魅力 (CHA)", () => { part.CastingAbility = StatType.Charisma; Refresh(); },
                height: 36f, selected: part.CastingAbility == StatType.Charisma, interactable: editable, flexW: 1f);

            var castType = part.GetCastingType();
            var typeRow = CreateRow(contentRoot, 40f, 10f);
            CreateNativeButton(typeRow.transform, "奥术施法", () => { part.SetCastingType(SphereCastingType.Arcane); Refresh(); },
                height: 36f, selected: castType == SphereCastingType.Arcane, interactable: editable, flexW: 1f);
            CreateNativeButton(typeRow.transform, "神术施法", () => { part.SetCastingType(SphereCastingType.Divine); Refresh(); },
                height: 36f, selected: castType == SphereCastingType.Divine, interactable: editable, flexW: 1f);
            CreateNativeButton(typeRow.transform, "异能施法", () => { part.SetCastingType(SphereCastingType.Psychic); Refresh(); },
                height: 36f, selected: castType == SphereCastingType.Psychic, interactable: editable, flexW: 1f);

            AddSectionHeader("2. 通用缺陷（General Drawbacks）");
            AddTraditionToggleRow("语言成分 (Verbal Casting, +1)",
                "施法打破潜行，且在魔法沉默区域无法施法",
                part.VerbalCasting, editable, () => { part.VerbalCasting = !part.VerbalCasting; Refresh(); });

            AddTraditionToggleRow("准备魔法 (Prepared Caster, +1)",
                "休息后必须将魔力点预先分配到各魔域",
                part.PreparedCaster, editable, () => { part.PreparedCaster = !part.PreparedCaster; Refresh(); });

            AddTraditionToggleRow("情绪成分 (Emotional Casting, +1)",
                "受恐惧/负面情绪影响时无法施法（可用逻辑超魔克服）",
                part.EmotionalCasting, editable, () => { part.EmotionalCasting = !part.EmotionalCasting; Refresh(); });

            var somCard = AddNativeActionCard("姿势成分 (Somatic Casting)", $"当前选择：{part.SomaticRank} 阶", null, null);
            CreateNativeButton(somCard.ActionParent, "0 阶", () => { part.SomaticRank = 0; Refresh(); },
                width: 72f, height: 32f, selected: part.SomaticRank == 0, interactable: editable);
            CreateNativeButton(somCard.ActionParent, "1 阶 (中/重甲)", () => { part.SomaticRank = 1; Refresh(); },
                width: 118f, height: 32f, selected: part.SomaticRank == 1, interactable: editable);
            CreateNativeButton(somCard.ActionParent, "2 阶 (任意甲盾)", () => { part.SomaticRank = 2; Refresh(); },
                width: 118f, height: 32f, selected: part.SomaticRank == 2, interactable: editable);

            AddSectionHeader("3. 优势（Boons，每项消耗 2 项通用缺陷）");
            AddTraditionToggleRow("愈战愈勇 (Empowered Abilities)",
                "SP <= 50% 时 CL +1（表现），SP = 0 时 CL +2",
                part.BoonEmpowered, editable, () => { part.BoonEmpowered = !part.BoonEmpowered; Refresh(); });

            AddTraditionToggleRow("濒死顽强 (Deathful Magic)",
                "HP <= 50% 时 CL +1（表现），HP <= 25% 时 CL +2",
                part.BoonDeathful, editable, () => { part.BoonDeathful = !part.BoonDeathful; Refresh(); });

            var actionRow = CreateRow(contentRoot, 44f, 12f);
            CreateNativeButton(actionRow.transform, "套用「标准法师」预设", () =>
            {
                part.ApplyWizardStandardPreset();
                statusMessage = "已套用标准法师源流预设（智力/准备/语言/姿势×2）。";
                Refresh();
            }, height: 38f, interactable: editable, flexW: 1f);

            CreateNativeButton(actionRow.transform, "确认并锁定魔道源流", () =>
            {
                part.TraditionLocked = true;
                part.ResetOnRest(SpheresRules.GetSpellPoolMax(desc));
                if (SpheresCore.SpellPoolResource != null && desc.Resources != null)
                    desc.Resources.Restore(SpheresCore.SpellPoolResource);
                statusMessage = "魔道源流已锁定并生效！";
                Refresh();
            }, height: 38f, selected: !part.TraditionLocked && valid, interactable: editable && valid, flexW: 1f);

            AddSectionHeader("4. 未兑换缺陷额外魔力点对照表");
            AddNativeInfoCard($"当前域法总等级 {totalLv} 级 | 未兑换缺陷 {unspent} 项 → 当前加成 +{bonusSp} SP",
                "未用于兑换「优势」的通用缺陷，按以下规则随域法职业总等级（L）提供额外魔力点：\n" +
                "• 1 项缺陷：1 + L/6    （1级 +1 | 6级 +2 | 12级 +3 | 18级 +4）\n" +
                "• 2 项缺陷：1 + L/3    （1级 +1 | 3级 +2 | 6级 +3 | 9级 +4 | 12级 +5 | 15级 +6 | 18级 +7）\n" +
                "• 3 项缺陷：(L+1)/2   （1级 +1 | 3级 +2 | 5级 +3 | 7级 +4 | 9级 +5 | 11级 +6 | 15级 +8 | 19级 +10）\n" +
                "• 4 项缺陷：1 + 2L/3  （1级 +1 | 3级 +3 | 6级 +5 | 9级 +7 | 12级 +9 | 15级 +11 | 18级 +13 | 20级 +14）\n" +
                "• 5+ 项缺陷：L          （每 1 域法职业等级 +1 点，20 级 +20）");
        }

        private void AddTraditionToggleRow(string title, string desc, bool isOn, bool editable, Action onToggle)
        {
            var card = AddNativeActionCard(title, desc, null, null);
            CreateNativeButton(card.ActionParent, isOn ? "已选择" : "未选择", onToggle,
                width: 100f, height: 32f, selected: isOn, interactable: editable);
        }

        // ---------- Tab 2: Capability Workbench (Categorized list -> opens Metamagic-style Modal) ----------
        private void BuildWorkbenchTab(UnitEntityData unit, UnitPartSpheres part)
        {
            var desc = unit.Descriptor;
            var unlockedProviders = SphereWorkbenchRegistry.GetUnlockedProviders(desc);

            if (unlockedProviders.Count == 0)
            {
                AddNativeInfoCard("尚未掌握可定制魔域",
                    "当前角色尚未掌握任何支持工作台定制的魔域。\n请在角色升级或专长选择中学习基础魔域（如「破坏魔域（基础）」）。");
                return;
            }

            foreach (var provider in unlockedProviders)
            {
                var capturedProvider = provider;
                AddSectionHeader($"{capturedProvider.DisplayName}  —  点击能力打开自定义窗口");

                var defaultRecipe = capturedProvider.CreateDefaultRecipe();
                capturedProvider.NormalizeRecipe(desc, defaultRecipe);
                var baseCard = AddNativeActionCard(
                    $"{capturedProvider.DisplayName} · 基础能力（可自定义）",
                    "点击右侧「自定义」组合魔域天赋并登录至法术书（0~10 环）",
                    capturedProvider.GetIcon(defaultRecipe),
                    () => OpenModal(unit, capturedProvider, null));
                CreateNativeButton(baseCard.ActionParent, "自定义", () => OpenModal(unit, capturedProvider, null),
                    width: 104f, height: 34f, selected: true);

                var regList = part.RegisteredSpells
                    .Where(r => r.GetEffectiveRecipe().SphereId == capturedProvider.SphereId)
                    .OrderBy(r => r.Circle)
                    .ToArray();

                foreach (var reg in regList)
                {
                    var capturedReg = reg;
                    var effRecipe = capturedReg.GetEffectiveRecipe();
                    int cost = capturedProvider.CalculateCost(desc, effRecipe);

                    var regCard = AddNativeActionCard(
                        $"[{capturedReg.Circle} 环] {capturedReg.CustomName}",
                        $"模板：{effRecipe.TemplateKey}  |  消耗：{cost} SP  |  已登录法术书",
                        capturedProvider.GetIcon(effRecipe),
                        () => OpenModal(unit, capturedProvider, capturedReg),
                        effRecipe.BorderIndex,
                        effRecipe.BorderColorIndex);

                    CreateNativeButton(regCard.ActionParent, "编辑", () =>
                    {
                        OpenModal(unit, capturedProvider, capturedReg);
                    }, width: 80f, height: 32f);

                    CreateNativeButton(regCard.ActionParent, "移除", () =>
                    {
                        SpheresRules.UnregisterCustomSpellFromBook(unit, capturedReg);
                        statusMessage = $"已从法术书移除「{capturedReg.CustomName}」。";
                        Refresh();
                    }, width: 80f, height: 32f);
                }
            }
        }
    }
}
