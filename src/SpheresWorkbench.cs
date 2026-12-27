using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.EntitySystem.Entities;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CallOfTheWild.Wrath.Prototype
{
    internal sealed partial class SpheresServicePagePCView
    {
        private sealed class Pattern
        {
            internal ISphereWorkbenchProvider Provider;
            internal WorkbenchTemplateOption Option;
            internal string Id => Provider.SphereId + "/" + Option.Key;
            internal string Title => Option.Key=="Enhance" ? "结附" : Option.Label;
        }

        private sealed class Draft
        {
            internal Pattern Pattern;
            internal RegisteredSphereSpell Entry;
            internal SphereAbilityRecipe Recipe;
            internal string Name;
            internal int Circle;
        }

        // Session only. Never bind an input or an unsaved recipe to a savegame object.
        private sealed class Session
        {
            internal readonly Dictionary<string,Draft> Drafts=new Dictionary<string,Draft>();
            internal readonly Dictionary<RegisteredSphereSpell,Draft> Edits=new Dictionary<RegisteredSphereSpell,Draft>();
            internal readonly HashSet<string> Folded=new HashSet<string>();
            internal Draft Current;
            internal bool Book;
            internal string Search="";
        }

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnitEntityData,Session> sessions =
            new System.Runtime.CompilerServices.ConditionalWeakTable<UnitEntityData,Session>();
        private readonly List<Pattern> patterns=new List<Pattern>();
        private RectTransform bench,leftButtons,fields,actions;
        private Pane library,choices,preview;
        private Session session;
        private Draft draft => session.Current;
        private SphereAbilityRecipe recipe => draft.Recipe;
        private ISphereWorkbenchProvider provider => draft.Pattern.Provider;
        private UnitEntityData benchUnit;
        private UnitPartSpheres benchPart;
        private TextMeshProUGUI previewName,sheetPool,sheetUnit;
        private bool metaExpanded,frameExpanded,removePending;
        private string openGroup,openCategory;
        private TMP_InputField searchInput;
        private readonly Dictionary<string,string> choiceCategories=new Dictionary<string,string>();

        private void HideWorkbench()
        {
            if(bench!=null) bench.gameObject.SetActive(false);
            removePending=false;
        }

        private void Feedback(string message)
        {
            statusMessage=message;
            if(statusText!=null) statusText.text=message;
        }

        private Pattern FindPattern(SphereAbilityRecipe r) =>
            patterns.FirstOrDefault(p=>p.Provider.SphereId==r.SphereId &&
                (p.Option.Key==r.TemplateKey || p.Option.Key=="Enhance" && r.TemplateKey=="EnhanceMass"));

        private Draft Fresh(Pattern pattern,RegisteredSphereSpell existing=null)
        {
            var r=existing?.GetEffectiveRecipe().Clone() ?? pattern.Provider.CreateDefaultRecipe();
            if(existing==null) r.TemplateKey=pattern.Option.Key;
            pattern.Provider.NormalizeRecipe(benchUnit.Descriptor,r);
            return new Draft{Pattern=pattern,Entry=existing,Recipe=r,
                Name=existing?.CustomName??pattern.Title,Circle=existing?.Circle??1};
        }

        private void SelectPattern(Pattern pattern,RegisteredSphereSpell entry=null,bool reset=false)
        {
            Draft selected;
            if(entry!=null)
            {
                if(reset || !session.Edits.TryGetValue(entry,out selected))
                    session.Edits[entry]=selected=Fresh(pattern,entry);
            }
            else if(reset || !session.Drafts.TryGetValue(pattern.Id,out selected))
                session.Drafts[pattern.Id]=selected=Fresh(pattern);
            session.Book=entry!=null;
            session.Current=selected;
            ClearFolds();
            Feedback("");
            DrawLibrary();
            DrawEditor();
        }

        private void ClearFolds()
        {
            removePending=metaExpanded=frameExpanded=false;
            openCategory=openGroup=null;
            choiceCategories.Clear();
        }

        private void OpenSheet(UnitEntityData unit,UnitPartSpheres part,string title,
            out RectTransform left,out RectTransform middle,out RectTransform right)
        {
            if(bench!=null)
            {
                bench.gameObject.SetActive(false);
                Destroy(bench.gameObject);
            }
            benchUnit=unit; benchPart=part;
            session=sessions.GetValue(unit,_=>new Session());
            ResolveWorkbenchFont();
            bench=Panel(transform,"CotW_ParchmentSheet",.036f,.145f,.964f,.847f);
            Paint(bench,Color.clear,true);
            var top=Panel(bench,"Header",0,1,1,1,0,-43);
            sheetUnit=Ink(Panel(top,"Unit",0,0,.36f,1),unit.CharacterName+"    施法者等级 "+SpheresRules.GetBaseCasterLevel(unit.Descriptor),
                16,MutedInk,TextAlignmentOptions.MidlineLeft);
            Ink(Panel(top,"Title",.36f,0,.64f,1),title,23,TitleInk);
            sheetPool=Ink(Panel(top,"Pool",.64f,0,1,1),"魔力池    "+SpheresRules.GetCurrentSpellPoints(unit.Descriptor)+" / "+
                SpheresRules.GetSpellPoolMax(unit.Descriptor),17,TitleInk,TextAlignmentOptions.MidlineRight);
            Mark(Panel(bench,"Line",0,1,1,1,0,-48,0,-44),SphereInk.Mark.Rule);
            var body=Panel(bench,"Columns",0,0,1,1,0,2,0,-55);
            left=Panel(body,"Library",0,0,.22f,1,0,0,-9);
            middle=Panel(body,"Editor",.22f,0,.68f,1,10,0,-10);
            right=Panel(body,"Preview",.68f,0,1,1,10);
            foreach(float split in new[]{.22f,.68f})
                Mark(Panel(body,"Divider",split,0,split,1,-3,0,3),SphereInk.Mark.Rule);
        }

        private void BuildWorkbenchTab(UnitEntityData unit,UnitPartSpheres part)
        {
            OpenSheet(unit,part,"魔域工作台",out var left,out var middle,out var right);
            ClearFolds();
            Feedback("");
            patterns.Clear();
            foreach(var p in SphereWorkbenchRegistry.GetUnlockedProviders(unit.Descriptor))
                foreach(var option in p.GetTemplates(unit.Descriptor))
                    patterns.Add(new Pattern{Provider=p,Option=option});
            if(patterns.Count==0)
            {
                Ink(bench,"请先在升级或专长选择中学习可定制的基础魔域。",18,MutedInk);
                return;
            }
            foreach(var e in session.Edits.Keys.Where(e=>!part.RegisteredSpells.Contains(e)).ToList()) session.Edits.Remove(e);
            if(draft!=null && (draft.Entry!=null && !part.RegisteredSpells.Contains(draft.Entry)
                || !patterns.Any(p=>p.Id==draft.Pattern.Id))) session.Current=null;
            if(draft==null)
            {
                var initial=patterns[0];
                if(!session.Drafts.TryGetValue(initial.Id,out var first))
                    session.Drafts[initial.Id]=first=Fresh(initial);
                session.Current=first;
                session.Book=false;
            }
            leftButtons=Panel(left,"Modes",0,1,1,1,0,-37);
            var search=Panel(left,"Search",0,1,1,1,2,-80,-2,-43);
            Ink(Panel(search,"Caption",0,0,0,1,0,0,43,0),"搜索",15,MutedInk);
            searchInput=CreateNativeInputField(Panel(search,"Query",0,0,1,1,45,0,-2,0),session.Search,
                s=>{session.Search=s;DrawLibrary(true);});
            Place((RectTransform)searchInput.transform);
            library=ScrollPane(left,86,0);
            fields=Panel(middle,"Identity",0,1,1,1,4,-86,-11);
            choices=ScrollPane(middle,91,0);
            preview=ScrollPane(right,0,158);
            actions=Panel(right,"Actions",0,0,1,0,6,0,-10,155);
            DrawLibrary(true);
            DrawEditor();
        }

        private static int Cost(ISphereWorkbenchProvider p,UnitEntityData unit,SphereAbilityRecipe r) =>
            p.CalculateCost(unit.Descriptor,r)+SpheresRules.CalculateMetamagicMaskExtraSp(unit.Descriptor,r.MetamagicMask);

        private void ChangeList(bool book)
        {
            session.Book=book;
            session.Search="";
            searchInput.SetTextWithoutNotify("");
            DrawLibrary(true);
        }

        private void DrawLibrary(bool reset=false)
        {
            ClearChildren(leftButtons);
            Choice(Panel(leftButtons,"New",0,0,.5f,1,0,0,-2),"新建",()=>ChangeList(false),!session.Book);
            Choice(Panel(leftButtons,"Saved",.5f,0,1,1,2),"已录入 "+benchPart.RegisteredSpells.Count,
                ()=>ChangeList(true),session.Book);
            ClearChildren(library.Root);
            string query=(session.Search??"").Trim();
            bool Matches(string text)=>string.IsNullOrEmpty(query)||text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
            int found=0;
            if(session.Book)
            {
                foreach(var e in benchPart.RegisteredSpells.OrderBy(x=>x.Circle))
                {
                    var r=e.GetEffectiveRecipe().Clone();
                    var p=FindPattern(r);
                    var title=p?.Title??"未解锁";
                    if(!Matches(e.CustomName+" "+title+" "+p?.Provider.DisplayName))continue;
                    found++;
                    if(p!=null)p.Provider.NormalizeRecipe(benchUnit.Descriptor,r);
                    string extra=p==null?"未解锁":title+" · "+Cost(p.Provider,benchUnit,r)+" SP";
                    LibraryRow(e.CustomName,e.Circle+" 环 · "+extra,p?.Provider.GetIcon(r),
                        e==draft.Entry,()=>{if(p!=null) SelectPattern(p,e);else Feedback("当前角色尚未解锁该法术模板。");},r);
                }
            }
            else foreach(var group in patterns.GroupBy(p=>p.Provider))
            {
                var p=group.Key;
                var list=group.Where(item=>Matches(item.Title+" "+p.DisplayName+" "+item.Option.Prefix)).ToArray();
                if(list.Length==0)continue;
                found+=list.Length;
                bool closed=query.Length==0 && session.Folded.Contains(p.SphereId);
                Choice(library.Root,(closed?"＋ ":"－ ")+p.DisplayName,()=>{
                    if(!session.Folded.Remove(p.SphereId))session.Folded.Add(p.SphereId);DrawLibrary();
                },height:33);
                if(closed)continue;
                foreach(var item in list)
                {
                    var r=p.CreateDefaultRecipe();
                    r.TemplateKey=item.Option.Key;
                    var icon=p.GetOptionIcon("Template",r.TemplateKey)??p.GetIcon(r);
                    LibraryRow(item.Title,null,icon,draft.Entry==null&&draft.Pattern.Id==item.Id,()=>SelectPattern(item));
                }
            }
            if(found==0)Paragraph(library.Root,query.Length>0?"未找到匹配的能力。":"尚未录入法术。");
            library.Reflow(reset);
        }

        private void LibraryRow(string title,string detail,Sprite icon,bool selected,Action onClick,SphereAbilityRecipe r=null)
        {
            var row=Panel(library.Root,"Ability");
            var hit=Paint(row,new Color(.6f,.5f,.36f,.06f),true);
            Click(hit,onClick);
            if(selected)Mark(Panel(row,"Selection"),SphereInk.Mark.Wash);
            Emblem(Panel(row,"Frame",0,.5f,0,.5f,7,-20,47,20),icon,r?.BorderIndex??0,r?.BorderColorIndex??0);
            var name=Ink(row,title+(detail!=null?"\n"+detail:""),detail==null?16:15,
                selected?TitleInk:InkPrimary,TextAlignmentOptions.MidlineLeft);
            Place(name.rectTransform,0,0,1,1,55,3,-3,-3);
            float width=Mathf.Max(64,library.Root.rect.width-69);
            float h=Mathf.Max(52,Mathf.Ceil(name.GetPreferredValues(name.text,width,0).y)+12);
            AddLayoutElement(row.gameObject,minH:h,prefH:h,flexW:1);
        }

        private void DrawEditor()
        {
            NormalizeDraft();
            ClearChildren(fields);
            Ink(Panel(fields,"Title",0,.54f,1,1),draft.Pattern.Title+"    ·    "+provider.DisplayName,20,TitleInk);
            var row=Panel(fields,"Name",0,0,1,0,1,2,-1,41);
            Ink(Panel(row,"Label",0,0,0,1,0,0,69),"法术名称",15,MutedInk);
            var input=CreateNativeInputField(Panel(row,"Input",0,0,1,1,73,0,-137),draft.Name,
                val=>{
                    bool wasEmpty=string.IsNullOrWhiteSpace(draft.Name);
                    draft.Name=val;
                    if(previewName!=null)previewName.text=val;
                    Feedback("草稿已修改，尚未写入法术书。");
                    if(removePending || wasEmpty!=string.IsNullOrWhiteSpace(val))
                    {removePending=false;DrawActions();}
                });
            Place((RectTransform)input.transform);
            void Circle(int change)
            {
                draft.Circle=Mathf.Clamp(draft.Circle+change,0,10);
                removePending=false;
                Feedback("草稿已修改，尚未写入法术书。");
                DrawEditor();
            }
            Choice(Panel(row,"Lower",1,0,1,1,-129,0,-93),"－",()=>Circle(-1),enabled:draft.Circle>0);
            Ink(Panel(row,"Ring",1,0,1,1,-93,0,-37),draft.Circle+" 环",16,TitleInk);
            Choice(Panel(row,"Higher",1,0,1,1,-36),"＋",()=>Circle(1),enabled:draft.Circle<10);
            DrawOptions(true);
        }

        private void NormalizeDraft()
        {
            if(provider.SphereId==SphereIds.Enhancement && string.IsNullOrEmpty(recipe.GetSelection("Effect1")))
                recipe.SetSelection("Effect1",SphereEnhancement.OptEquipMain);
            provider.NormalizeRecipe(benchUnit.Descriptor,recipe);
            if(recipe.TemplateKey==SphereCreation.TemplateAcidSplash&&!recipe.HasFlag("AcidSplashGround"))
                recipe.SetFlag("Larger",false);
        }

        private void Change(Action change)
        {
            change();
            removePending=false;
            NormalizeDraft();
            Feedback("草稿已修改，尚未写入法术书。");
            DrawOptions();
        }

        private void Grid(Transform parent,int count,Func<int,string> title,Func<int,bool> active,Action<int> select)
        {
            if(count==0)return;
            int maxLen=Enumerable.Range(0,count).Max(i=>title(i).Length);
            float available=Mathf.Max(200,choices.Root.rect.width-14);
            int n=Mathf.Clamp((int)(available/Mathf.Max(76,Math.Min(230,maxLen*16+19))),1,5);
            n=Math.Min(count,n);
            for(int i=0;i<count;i+=n)
            {
                int h=Mathf.Max(36,12+21*Mathf.CeilToInt(maxLen*16f/(available/n-14)));
                var row=CreateRow(parent,h,6);
                for(int j=i;j<Math.Min(count,i+n);j++)
                {
                    int index=j;
                    Choice(row.transform,title(index),()=>select(index),active(index),height:h);
                }
            }
        }

        private void ShowGroup(WorkbenchChoiceGroup group)
        {
            var list=group.Items.ToList();
            if(group.IsNullable)list.Insert(0,new WorkbenchOptionItem("",string.IsNullOrEmpty(group.NullLabel)?"无":group.NullLabel,""));
            string key=group.GroupId, current=recipe.GetSelection(key);
            var currentItem=list.FirstOrDefault(it=>it.Id==current);
            if(list.Count>7 || list.Select(it=>it.GroupKey).Distinct().Count()>1)
            {
                var groups=list.GroupBy(i=>i.GroupKey??"").ToList();
                string currentCategory=currentItem?.GroupKey??"";
                if(!choiceCategories.TryGetValue(key,out string selected) || !groups.Any(g=>g.Key==selected))
                    selected=currentCategory;
                var category=groups.FirstOrDefault(g=>g.Key==selected)??groups[0];
                bool expanded=openGroup==key || (openGroup==null && key=="Effect1");
                string text=group.Title+"    "+(currentItem?.Label??"请选择");
                Choice(choices.Root,(expanded?"－ ":"＋ ")+text,()=>{openGroup=expanded?"":key;DrawOptions();},
                    height:text.Length>20?58:39);
                if(!expanded)return;
                if(groups.Count>1)
                {
                    Grid(choices.Root,groups.Count,i=>groups[i].First().GroupLabel??(groups[i].Count()==1?groups[i].First().Label:"其他"),
                        i=>groups[i]==category,i=>{choiceCategories[key]=groups[i].Key;DrawOptions();});
                    list=category.ToList();
                }
            }
            else Paragraph(choices.Root,group.Title,16,true);
            Grid(choices.Root,list.Count,i=>string.IsNullOrWhiteSpace(list[i].SubLabel)?list[i].Label:list[i].SubLabel,i=>list[i].Id==current,
                i=>Change(()=>recipe.SetSelection(key,list[i].Id)));
            if(!string.IsNullOrEmpty(currentItem?.Description))Paragraph(choices.Root,currentItem.Description,14);
        }

        private void Option(string title,string info,bool on,Action apply,bool enabled=true)
        {
            var band=Panel(choices.Root,"Option");
            var bg=Paint(band,on?new Color(.56f,.36f,.16f,.09f):new Color(.6f,.5f,.36f,.03f),true);
            if(enabled)Click(bg,()=>Change(apply));
            var tick=Mark(Panel(band,"Check",0,.5f,0,.5f,4,-13,30,13),SphereInk.Mark.Check);
            tick.Checked=on;
            var block=Panel(band,"Text",0,0,1,1,38,5,-5,-5);
            Stack(block,2);
            var label=Paragraph(block,title,16);
            label.color=enabled?TitleInk:MutedInk;
            if(!string.IsNullOrEmpty(info))Paragraph(block,info,14).color=MutedInk;
            float width=Mathf.Max(110,choices.Root.rect.width-56);
            float h=12;
            foreach(var tmp in block.GetComponentsInChildren<TextMeshProUGUI>(true))
                h+=Mathf.Max(tmp.fontSize+7,Mathf.Ceil(tmp.GetPreferredValues(tmp.text,width,0).y))+3;
            AddLayoutElement(band.gameObject,minH:h,prefH:h,flexW:1);
        }

        private void DrawOptions(bool reset=false)
        {
            var root=choices.Root;
            ClearChildren(root);
            var desc=benchUnit.Descriptor;
            var options=provider.GetTemplates(desc);
            if(draft.Entry!=null && options.Count>1)
            {
                Choice(root,(openCategory==null?"＋ ":"－ ")+"更换模板",()=>{
                    openCategory=openCategory==null?"templates":null;DrawOptions();
                });
                if(openCategory!=null)
                    Grid(root,options.Count,i=>options[i].Label,i=>options[i].Key==recipe.TemplateKey,i=>{
                        draft.Pattern=patterns.First(p=>p.Provider==provider && p.Option.Key==options[i].Key);
                        recipe.TemplateKey=options[i].Key;
                        ClearFolds();Feedback("已切换草稿模板，保存后生效。");DrawEditor();
                    });
            }
            if(!string.IsNullOrEmpty(draft.Pattern.Option.Description))Paragraph(root,draft.Pattern.Option.Description,14).color=MutedInk;
            foreach(var group in provider.GetChoiceGroups(desc,recipe))
                ShowGroup(group);
            var toggles=provider.GetToggleOptions(desc,recipe);
            if(toggles.Count>0){Divider(root);Paragraph(root,"自带强化",17,true);}
            foreach(var item in toggles)
            {
                string id=item.Id;
                bool on=recipe.HasFlag(id);
                if(id=="Mass"||id=="AlterBurstMode")
                {
                    bool mass=id=="Mass";
                    string[] values={"","Enemy","Ally","Both"};
                    string[] labels={"关闭","敌人","盟友","不分敌我"};
                    Paragraph(root,item.Label,16,true);
                    Grid(root,4,i=>labels[i],i=>SphereRuntime.Side(recipe,mass)==values[i],
                        i=>Change(()=>SphereRuntime.SetSide(recipe,mass,values[i])));
                    Paragraph(root,item.Description,14).color=MutedInk;
                    continue;
                }
                bool locked=id=="Larger" && recipe.TemplateKey==SphereCreation.TemplateAcidSplash && !recipe.HasFlag("AcidSplashGround");
                Option(item.Label,locked?"需先开启「兼覆地面」。":item.Description,on,()=>recipe.SetFlag(id,!on),!locked||on);
            }
            Divider(root);
            var feats=SpheresRules.CollectOwnedMetamagicFeats(desc);
            if(feats.Count>0 || recipe.MetamagicMask!=0)
            {
                Choice(root,(metaExpanded?"－ ":"＋ ")+"超魔专长    +"+SpheresRules.CalculateMetamagicMaskExtraSp(desc,recipe.MetamagicMask)+" SP",
                    ()=>{metaExpanded=!metaExpanded;DrawOptions();});
                if(metaExpanded)
                    foreach(var feat in feats)
                    {
                        bool on=recipe.HasMetamagic(feat.Flag);
                        Option(feat.Name+"    "+(feat.ExtraSp>=0?"+":"")+feat.ExtraSp+" SP",null,on,()=>recipe.SetMetamagic(feat.Flag,!on));
                    }
            }
            Choice(root,(frameExpanded?"－ ":"＋ ")+"图标与边框",()=>{frameExpanded=!frameExpanded;DrawOptions();});
            if(frameExpanded)
            {
                Grid(root,1+(templates?.BorderSprites?.Length??0),i=>i==0?"默认":"样式 "+i,i=>recipe.BorderIndex==i,
                    i=>Change(()=>recipe.BorderIndex=i));
                int colors=templates?.BorderColors?.Length??0;
                if(colors==0)colors=FallbackBorderColors.Length;
                for(int i=0;i<colors;i+=7)
                {
                    var row=CreateRow(root,32,6);
                    for(int j=i;j<Math.Min(colors,i+7);j++)
                    {
                        int ix=j;
                        var swatch=Choice(row.transform,"",()=>Change(()=>recipe.BorderColorIndex=ix),ix==recipe.BorderColorIndex,height:32);
                        Paint(Panel(swatch,"Color",0,0,1,1,5,5,-5,-5),GetBorderColor(ix));
                    }
                }
            }
            choices.Reflow(reset);
            DrawPreview(reset);
        }
    }
}
