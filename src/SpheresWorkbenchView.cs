// Native service page: only the controls are opaque. Leave the background, party
// roster and the surrounding service menu to the host game.
using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CallOfTheWild.Wrath.Prototype
{
    // Small procedural decorations. Use the UGUI mesh and mask, no texture cache
    // or per-frame painting. The diagram communicates selection, not world scale.
    internal sealed class SphereInk : MaskableGraphic
    {
        internal enum Mark { Wash, Check, Compass, Rule, Frame }
        internal Mark Shape;
        internal bool Checked;
        internal float Radius;
        internal string Side;
        internal bool Centered;

        protected override void OnPopulateMesh(VertexHelper v)
        {
            v.Clear();
            var box = rectTransform.rect;
            var origin = box.center;
            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color left, Color right)
            {
                int i = v.currentVertCount;
                v.AddVert(a,left,Vector2.zero); v.AddVert(b,left,Vector2.zero);
                v.AddVert(c,right,Vector2.zero); v.AddVert(d,right,Vector2.zero);
                v.AddTriangle(i,i+1,i+2); v.AddTriangle(i,i+2,i+3);
            }
            void Line(Vector2 a, Vector2 b, float width, Color ink)
            {
                var e = b - a;
                var t = new Vector2(-e.y,e.x).normalized * (width / 2);
                Quad(a-t,a+t,b+t,b-t,ink,ink);
            }
            void Diamond(Vector2 p, float size, Color ink) =>
                Quad(p-Vector2.right*size,p+Vector2.up*size,p+Vector2.right*size,p-Vector2.up*size,ink,ink);
            void Circle(Vector2 p, float r, float width, Color ink, bool dashed = false)
            {
                var from = p + Vector2.right*r;
                for (int i=1; i<=72; ++i)
                {
                    float a = i*Mathf.PI/36;
                    var to = p + new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r;
                    if (!dashed || i%2==0) Line(from,to,width,ink);
                    from = to;
                }
            }
            var brass = new Color(.50f,.36f,.18f,.85f);
            var wine = new Color(.39f,.13f,.20f,1);
            if (Shape == Mark.Frame)
            {
                var edge=new Color(.42f,.31f,.20f,.68f);
                var a=new Vector2(box.xMin,box.yMax);
                var b=new Vector2(box.xMax,box.yMin);
                Line(box.min,a,1,edge); Line(a,box.max,1,edge);
                Line(box.max,b,1,edge); Line(b,box.min,1,edge);
                return;
            }
            if (Shape == Mark.Wash)
            {
                Quad(box.min, new Vector2(box.xMin,box.yMax), box.max, new Vector2(box.xMax,box.yMin),
                    new Color(.42f,.20f,.27f,.48f),new Color(.42f,.20f,.27f,.03f));
                Line(box.min+Vector2.right,new Vector2(box.xMin+1,box.yMax),2,wine);
                return;
            }
            if (Shape == Mark.Rule)
            {
                var span = (box.width > box.height ? Vector2.right : Vector2.up) * (Mathf.Max(box.width,box.height)*.5f-4);
                Line(origin-span,origin+span,1,new Color(.38f,.27f,.18f,.51f));
                Diamond(origin-span,3,brass); Diamond(origin+span,3,brass);
                return;
            }
            if (Shape == Mark.Check)
            {
                Diamond(origin,12,new Color(.26f,.18f,.12f,1));
                Diamond(origin,10,brass);
                Diamond(origin,8,Checked ? wine : new Color(.89f,.82f,.68f,1));
                if (Checked)
                {
                    var gold = new Color(1,.92f,.68f,1);
                    Line(origin+new Vector2(-4,0),origin+new Vector2(-1,-3),2,gold);
                    Line(origin+new Vector2(-1,-3),origin+new Vector2(5,4),2,gold);
                }
                return;
            }
            float k = Mathf.Min(box.height/110f, box.width/236f);
            if (k<=0) return;
            var pale = new Color(.46f,.32f,.18f,.35f);
            for (int j=0;j<8;j++)
            {
                float a=j*Mathf.PI/4;
                var t=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                var h=new Vector2(-t.y,t.x);
                Line(origin+h*7*k,origin+t*49*k,.9f,pale);
                Line(origin-h*7*k,origin+t*49*k,.9f,pale);
            }
            Circle(origin,45*k,1,pale,true);
            Circle(origin,40*k,1,pale);
            var source=Centered ? origin : origin-Vector2.right*65*k;
            var target=Centered ? origin : origin+Vector2.right*42*k;
            var jade=new Color(.13f,.34f,.30f,1);
            if (Radius>0)
            {
                var r = Mathf.Clamp(17+Radius*1.6f,25,49)*k;
                Circle(target,r,1.6f,jade); Circle(target,r-4*k,1,jade,true);
                for (float x=-r; x<r; x+=6*k)
                {
                    var h = Mathf.Sqrt(Mathf.Max(0,r*r-x*x));
                    Line(target+new Vector2(x,-h),target+new Vector2(x,h),1,new Color(.14f,.36f,.27f,.24f));
                }
            }
            void Token(Vector2 p,bool enemy,bool lit)
            {
                Color c=lit ? (enemy ? wine : jade) : pale;
                Circle(p,10*k,2,c);
                if (enemy)
                {
                    Line(p-new Vector2(5,5)*k,p+new Vector2(5,5)*k,2,c);
                    Line(p-new Vector2(5,-5)*k,p+new Vector2(5,-5)*k,2,c);
                }
                else Diamond(p,6*k,c);
            }
            if (Centered)
            {
                Token(origin+new Vector2(15,7)*k,true,Side!="Ally");
                Token(origin-new Vector2(15,7)*k,false,Side!="Enemy");
            }
            else
            {
                Line(source,target,1,brass);
                Token(target,Side!="Ally",true);
                Diamond(source,11*k,brass); Diamond(source,7*k,wine);
            }
        }
    }

    internal sealed partial class SpheresServicePagePCView
    {
        private static readonly Color TitleInk = new Color(.36f,.12f,.12f,1);
        private static readonly Color MutedInk = new Color(.36f,.27f,.18f,1);
        private static readonly Color RedTab = new Color(.37f,.18f,.25f,.96f);
        private static readonly Color PaperTab = new Color(.57f,.45f,.31f,.14f);

        private void ResolveWorkbenchFont()
        {
            // Resolve after localization/font substitutions. A menu label can use a
            // glow/outline preset, so take only its font, never its styled material.
            if (templates==null || windowsRoot==null) return;
            var menu=windowsRoot.Find("ServiceWindowMenuPCView");
            var font=templates.BodyFont;
            if(menu!=null && (font==null || !font.HasCharacter('手') || !font.HasCharacter('器')))
            {
                var localized=menu.GetComponentsInChildren<TextMeshProUGUI>(true)
                    .Select(t=>t.font).FirstOrDefault(f=>f!=null && f.HasCharacter('手') && f.HasCharacter('器'));
                if(localized!=null)font=localized;
            }
            if(font==null)return;
            templates.BodyFont=font;
            templates.BodyFontMaterial=font.material;
        }

        private static RectTransform Panel(Transform parent, string name, float left=0, float bottom=0,
            float right=1, float top=1, float x1=0, float y1=0, float x2=0, float y2=0)
        {
            var rt = (RectTransform)new GameObject(name,typeof(RectTransform)).transform;
            rt.SetParent(parent,false);
            Place(rt,left,bottom,right,top,x1,y1,x2,y2);
            return rt;
        }

        private static void Place(RectTransform rt,float left=0,float bottom=0,float right=1,float top=1,
            float x1=0,float y1=0,float x2=0,float y2=0)
        {
            rt.anchorMin=new Vector2(left,bottom);
            rt.anchorMax=new Vector2(right,top);
            rt.offsetMin=new Vector2(x1,y1);
            rt.offsetMax=new Vector2(x2,y2);
        }

        private static SphereInk Mark(RectTransform rect, SphereInk.Mark shape)
        {
            var m=rect.gameObject.AddComponent<SphereInk>();
            m.Shape=shape;
            m.raycastTarget=false;
            return m;
        }

        private static Image Paint(Transform rect,Color color,bool hit=false,Sprite sprite=null)
        {
            var img=rect.gameObject.AddComponent<Image>();
            img.sprite=sprite;
            img.color=color;
            img.raycastTarget=hit;
            return img;
        }

        private TextMeshProUGUI Ink(Transform parent,string text,int size,Color color,
            TextAlignmentOptions align=TextAlignmentOptions.Center)
        {
            var label=CreateText("Ink",parent,text,size,color);
            label.fontStyle=FontStyles.Normal;
            label.fontWeight=FontWeight.Regular;
            label.richText=false;
            label.raycastTarget=false;
            label.alignment=align;
            label.enableAutoSizing=false;
            label.enableWordWrapping=true;
            Place(label.rectTransform);
            return label;
        }

        private TextMeshProUGUI Paragraph(Transform parent,string text,int size=15,bool heading=false)
        {
            var label=Ink(parent,text,size,heading?TitleInk:InkPrimary,
                heading?TextAlignmentOptions.Center:TextAlignmentOptions.TopLeft);
            AddLayoutElement(label.gameObject,minW:0,flexW:1,minH:size+7);
            return label;
        }

        private static void Divider(Transform parent)
        {
            var rule=Panel(parent,"Rule");
            Mark(rule,SphereInk.Mark.Rule);
            AddLayoutElement(rule.gameObject,minH:8,prefH:8,flexW:1);
        }

        private static void Stack(Transform root,int gap=6,int pad=0)
        {
            var v=root.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing=gap;
            v.padding=new RectOffset(pad,pad,pad,pad);
            v.childControlWidth=v.childControlHeight=v.childForceExpandWidth=true;
            v.childForceExpandHeight=false;
            v.childAlignment=TextAnchor.UpperLeft;
        }

        private sealed class Pane
        {
            internal RectTransform Root;
            internal ScrollRect Scroll;
            internal void Reflow(bool reset=false)
            {
                float old=reset?0:Root.anchoredPosition.y;
                Scroll.StopMovement();
                LayoutRebuilder.ForceRebuildLayoutImmediate(Root);
                Root.anchoredPosition=new Vector2(0,Mathf.Clamp(old,0,
                    Mathf.Max(0,Root.rect.height-Scroll.viewport.rect.height)));
            }
        }

        private Pane ScrollPane(Transform parent,float top,float bottom)
        {
            var box=Panel(parent,"Scroll",0,0,1,1,0,bottom,0,-top);
            var sr=box.gameObject.AddComponent<ScrollRect>();
            var view=Panel(box,"Viewport",0,0,1,1,0,0,-9,0);
            Paint(view,Color.clear,true);
            view.gameObject.AddComponent<RectMask2D>();
            var content=Panel(view,"Entries",0,1,1,1);
            content.pivot=new Vector2(.5f,1);
            Stack(content,6,4);
            var fit=content.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            sr.viewport=view; sr.content=content;
            sr.movementType=ScrollRect.MovementType.Clamped;
            sr.horizontal=false;
            sr.vertical=true;
            sr.scrollSensitivity=45;
            var track=Panel(box,"Track",1,0,1,1,-7,3,0,-3);
            Paint(track,new Color(.4f,.27f,.17f,.12f),true);
            var knob=Panel(track,"Thumb");
            var grip=Paint(knob,new Color(.43f,.28f,.16f,.72f),true);
            var bar=track.gameObject.AddComponent<Scrollbar>();
            bar.direction=Scrollbar.Direction.BottomToTop;
            bar.handleRect=knob;
            bar.targetGraphic=grip;
            sr.verticalScrollbar=bar;
            sr.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
            return new Pane{Root=content,Scroll=sr};
        }

        private void Click(Image background, Action onClick)
        {
            var b=background.gameObject.AddComponent<Button>();
            b.targetGraphic=background;
            var colors=b.colors;
            colors.highlightedColor=new Color(1.12f,1.08f,.96f,1);
            colors.pressedColor=new Color(.76f,.69f,.62f,1);
            colors.fadeDuration=.06f;
            b.colors=colors;
            b.onClick.AddListener(()=>{
                if (background!=null && background.gameObject.activeInHierarchy &&
                    bench!=null && bench.gameObject.activeInHierarchy && background.transform.IsChildOf(bench) &&
                    benchUnit==GetSelectedSphereUnit()) onClick();
            });
        }

        private RectTransform Choice(Transform parent,string text,Action action,bool selected=false,bool primary=false,
            bool enabled=true,float height=36,float fixedWidth=0)
        {
            var t=Panel(parent,"Choice");
            var bg=Paint(t,selected?RedTab:PaperTab,true);
            if(primary)
            {
                var src=windowsRoot.Find("InventoryPCView/Inventory/SmartItemButton/FrameImage/Button")
                    ?? windowsRoot.Find("MythicInfoPCView/MainContainer/LeftBlock/SpellbookButton");
                var model=src?.GetComponent<Image>() ?? src?.GetComponentInChildren<Image>(true);
                if(model!=null && model.sprite!=null)
                {
                    bg.sprite=model.sprite; bg.type=model.type;
                    bg.color=model.color.a>.2f ? model.color : Color.white;
                }
                else
                {
                    bg.sprite=templates?.NativeButtonSprite;
                    if(bg.sprite!=null && bg.sprite.border!=Vector4.zero) bg.type=Image.Type.Sliced;
                    bg.color=bg.sprite!=null?templates.NativeButtonColor:new Color(.24f,.20f,.26f,1);
                }
            }
            if(!primary || bg.sprite==null)Mark(Panel(t,"Frame"),SphereInk.Mark.Frame);
            if(enabled) Click(bg,action);
            else bg.color=new Color(.45f,.40f,.35f,.26f);
            var label=Ink(t,text,primary?17:15,enabled?(primary||selected?LightIvory:InkPrimary):MutedInk);
            Place(label.rectTransform,0,0,1,1,3,1,-3,-1);
            AddLayoutElement(t.gameObject,minW:fixedWidth,prefW:fixedWidth,flexW:fixedWidth==0?1:0,minH:height,prefH:height);
            return t;
        }

        private void Emblem(RectTransform parent,Sprite sprite,int border=0,int color=0)
        {
            Paint(parent,new Color(.18f,.14f,.11f,1));
            Paint(Panel(parent,"Bronze",0,0,1,1,1,1,-1,-1),new Color(.72f,.57f,.32f,1));
            Paint(Panel(parent,"Inset",0,0,1,1,3,3,-3,-3),new Color(.13f,.11f,.09f,1));
            if(sprite!=null) Paint(Panel(parent,"Icon",0,0,1,1,4,4,-4,-4),Color.white,false,sprite).preserveAspect=true;
            AttachNativeBorderOverlay(parent,border,color);
        }
    }
}
