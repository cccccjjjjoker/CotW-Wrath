using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.UnitLogic;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Stats;
using TMPro;
using UnityEngine;

namespace CallOfTheWild.Wrath.Prototype
{
    // Only the next-rest allocation is editable. A page-local checkpoint must
    // never replace the current pool, today's expenditure, or another unit's plan.
    internal sealed class SphereAllocationEdit
    {
        private readonly UnitPartSpheres part;
        private readonly int[] original;
        internal SphereAllocationEdit(UnitPartSpheres owner)
        {
            part=owner;
            original=SphereIds.AllSpheres.Select(part.GetPendingAllocated).ToArray();
        }
        internal bool Changed => !original.SequenceEqual(SphereIds.AllSpheres.Select(part.GetPendingAllocated));
        internal int Free(int cap) => Math.Max(0,cap-part.GetTotalPendingAllocated());
        internal void Adjust(string id,int step,int cap)
        {
            if(!part.TraditionLocked || !part.IsPreparedCaster || !SphereIds.AllSpheres.Contains(id))return;
            int current=part.GetPendingAllocated(id);
            part.SetPendingAllocation(id,current+Math.Max(-current,Math.Min(step,Free(cap))),cap);
        }
        internal bool Restore(bool today,int cap)
        {
            if(!part.TraditionLocked || !part.IsPreparedCaster)return false;
            var keys=SphereIds.AllSpheres;
            var values=today?keys.Select(part.GetAllocated).ToArray():original;
            int other=part.GetTotalPendingAllocated()-keys.Sum(part.GetPendingAllocated);
            if(values.Sum()+other>cap)return false;
            // Release points first so redistributing a full pool cannot lose points.
            foreach(var key in keys)part.SetPendingAllocation(key,0,cap);
            for(int i=0;i<keys.Length;i++)part.SetPendingAllocation(keys[i],values[i],cap);
            return true;
        }
    }

    internal sealed partial class SpheresServicePagePCView
    {
        private SphereAllocationEdit allocation;
        private string selectedSphere;
        private bool showBonusTable,showHotkeys;
        private enum Prompt { None, Wizard, Lock }
        private Prompt prompt;
        private readonly List<string> learnedSpheres=new List<string>();
        private static readonly Color JadeInk=new Color(.10f,.32f,.23f,1f);

        private void BuildFolio(UnitEntityData unit,UnitPartSpheres part)
        {
            bool same=benchUnit==unit && benchPart==part && bench!=null && bench.gameObject.activeSelf;
            if(!same){statusMessage="";showHotkeys=false;}
            OpenSheet(unit,part,TabNames[activeTab],out var left,out var middle,out var right);
            library=ScrollPane(left,0,0);
            choices=ScrollPane(middle,0,0);
            preview=ScrollPane(right,0,0);
            prompt=Prompt.None;
            showBonusTable=false;
            allocation=null;
            if(activeTab==0)
            {
                learnedSpheres.Clear();
                var d=unit.Descriptor;
                if(SpheresCore.HasDestructionSphere(d))learnedSpheres.Add(SphereIds.Destruction);
                if(SpheresCore.HasCreationSphere(d))learnedSpheres.Add(SphereIds.Creation);
                if(SpheresCore.HasEnhancementSphere(d))learnedSpheres.Add(SphereIds.Enhancement);
                if(SpheresCore.HasProtectionSphere(d))learnedSpheres.Add(SphereIds.Protection);
                selectedSphere=learnedSpheres.FirstOrDefault();
                if(part.TraditionLocked && part.IsPreparedCaster)allocation=new SphereAllocationEdit(part);
                DrawOverview();
                DrawPlan();
            }
            else DrawTradition();
            Feedback(statusMessage??"");
        }

        private void RefreshHotkey()
        {
            if(activeTab==0 && bench!=null && bench.gameObject.activeInHierarchy && benchUnit==GetSelectedSphereUnit())
            {
                DrawOverview();
                Feedback(statusMessage);
            }
            else Refresh();
        }

        private void Visit(int index)
        {
            if(index==activeTab && bench!=null && bench.gameObject.activeInHierarchy)return;
            activeTab=index;
            statusMessage="";
            SpheresHotkeySettings.IsCapturingHotkey=false;
            Refresh(true);
        }

        private static string Signed(int n)=>n>0?"+"+n:n.ToString();
        private static string StatName(StatType stat)=>stat==StatType.Intelligence?"智力":stat==StatType.Wisdom?"感知":"魅力";
        private static string TypeName(SphereCastingType type)=>type==SphereCastingType.Arcane?"奥术":type==SphereCastingType.Divine?"神术":"异能";
        private string MethodLabel()=>TypeName(benchPart.GetCastingType())+" · "+(benchPart.IsPreparedCaster?"准备施法":"自发施法");
        private void Heading(Transform root,string text)
        {
            var row=CreateRow(root,29,6).transform;
            Divider(row);
            var title=Ink(row,text,18,TitleInk);
            float w=title.preferredWidth+6;
            AddLayoutElement(title.gameObject,minW:w,prefW:w,flexW:0);
            Divider(row);
        }
        private void LineItem(Transform root,string title,string value,Color? tint=null)
        {
            var row=Panel(root,"Stat");
            AddLayoutElement(row.gameObject,minH:30,prefH:30,flexW:1);
            Ink(Panel(row,"Key",0,0,.59f,1),title,15,MutedInk,TextAlignmentOptions.MidlineLeft);
            Ink(Panel(row,"Value",.59f,0,1,1),value,16,tint??TitleInk,TextAlignmentOptions.MidlineRight);
            Paint(Panel(row,"Line",0,0,1,0,0,0,0,1),PaperTab);
        }
        private void Meter(Transform root,int current,int max)
        {
            var bar=Panel(root,"Pool");
            AddLayoutElement(bar.gameObject,minH:7,prefH:7,flexW:1);
            Paint(bar,PaperTab);
            Paint(Panel(bar,"Fill",0,0,max<=0?0:Mathf.Clamp01((float)current/max),1),MutedInk);
        }
        private void Crest(Transform root)
        {
            var sprite=SpheresCore.SpellPoolResource?.Icon;
            if(sprite!=null)
            {
                var row=Panel(root,"Crest");
                AddLayoutElement(row.gameObject,minH:60,prefH:60,flexW:1);
                Emblem(Panel(row,"Seal",.5f,.5f,.5f,.5f,-29,-29,29,29),sprite);
            }
            Paragraph(root,MethodLabel(),18,true);
        }
        private void DrawOverview()
        {
            var d=benchUnit.Descriptor;
            var p=benchPart;
            var root=library.Root;
            ClearChildren(root);
            Heading(root,"施法总览");
            Crest(root);
            LineItem(root,"施法主属性",StatName(p.CastingAbility)+" "+Signed(SpheresRules.GetCastingModifier(d)));
            LineItem(root,"域法总等级",SpheresRules.GetTotalSphereClassLevel(d).ToString());
            LineItem(root,"基础施法等级",SpheresRules.GetBaseCasterLevel(d).ToString());
            LineItem(root,"魔术加值",Signed(SpheresRules.GetMSB(d)));
            LineItem(root,"魔术防御",SpheresRules.GetMSD(d).ToString());
            Choice(root,p.TraditionLocked?"查看已锁定的源流":"配置魔道源流",()=>Visit(1),primary:!p.TraditionLocked);
            Heading(root,"今日魔力");
            int cur=SpheresRules.GetCurrentSpellPoints(d),cap=SpheresRules.GetSpellPoolMax(d);
            Paragraph(root,cur+" / "+cap,22,true);
            Meter(root,cur,cap);
            Divider(root);
            Choice(root,"魔域快捷键    "+SpheresHotkeySettings.FormatHotkey(),()=>{
                showHotkeys=!showHotkeys; SpheresHotkeySettings.IsCapturingHotkey=false; DrawOverview();
            },showHotkeys);
            if(showHotkeys)
            {
                bool capture=SpheresHotkeySettings.IsCapturingHotkey;
                Paragraph(root,capture?"按下新组合键，按 Esc 取消。":"支持 Ctrl、Alt、Shift 组合键。");
                Choice(root,capture?"取消录入":"修改快捷键",()=>{
                    SpheresHotkeySettings.IsCapturingHotkey=!capture;
                    DrawOverview();
                },capture);
                Choice(root,"恢复默认 (P)",()=>{
                    SpheresHotkeySettings.IsCapturingHotkey=false;
                    SpheresHotkeySettings.ResetToDefault();
                    DrawOverview(); Feedback("已恢复默认快捷键 P。");
                },enabled:!SpheresHotkeySettings.IsDefault||capture);
            }
            library.Reflow();
        }

        private static Sprite DomainImage(string id)
        {
            switch(id)
            {
                case SphereIds.Destruction:return SphereDestruction.BlastParent?.Icon;
                case SphereIds.Creation:return SphereCreation.CreateParent?.Icon;
                case SphereIds.Enhancement:return SphereEnhancement.EnhanceParent?.Icon;
                case SphereIds.Protection:return SphereProtection.AegisParent?.Icon;
                default:return null;
            }
        }

        private void DrawPlan()
        {
            var root=choices.Root;
            ClearChildren(root);
            var p=benchPart;
            int cap=SpheresRules.GetSpellPoolMax(benchUnit.Descriptor);
            bool preparing=allocation!=null;
            Heading(root,preparing?"魔力分配":"已掌握魔域");
            if(!p.TraditionLocked)Paragraph(root,"请先在「魔道源流」中确认并锁定源流，才能使用魔力。");
            else if(!preparing)Paragraph(root,"自发施法共用魔力池，无需预先分配。");
            if(learnedSpheres.Count==0)Paragraph(root,"升级或选择「额外魔域天赋」时可学习基础魔域。");
            // Keep General and any existing allocations visible, even after losing a sphere.
            var ids=preparing?learnedSpheres.Concat(SphereIds.AllSpheres.Except(learnedSpheres)):learnedSpheres;
            foreach(string id in ids)
            {
                bool known=learnedSpheres.Contains(id);
                bool usable=known||id==SphereIds.General;
                int assigned=p.GetAllocated(id),next=preparing?p.GetPendingAllocated(id):0;
                if(!usable && assigned==0 && next==0)continue;
                var row=Panel(root,"Domain");
                AddLayoutElement(row.gameObject,minH:42,prefH:42,flexW:1);
                var bg=Paint(row,Color.clear,known);
                if(known)Click(bg,()=>{selectedSphere=id;DrawPlan();});
                if(id==selectedSphere)Mark(Panel(row,"Active"),SphereInk.Mark.Wash);
                var icon=DomainImage(id);
                if(icon!=null)Emblem(Panel(row,"Icon",0,.5f,0,.5f,4,-19,42,19),icon);
                string label=SphereIds.DisplayName(id)+(usable?"":"（未掌握）");
                Ink(Panel(row,"Name",0,0,.45f,1,icon==null?5:49),label,16,TitleInk,TextAlignmentOptions.MidlineLeft);
                string info=preparing?$"今日剩余 {p.GetRemainingPrepared(id)} / {assigned}    已用 {p.GetSpent(id)}"
                    :$"施法等级 {SpheresRules.GetSphereCasterLevel(benchUnit.Descriptor,id)}    豁免 DC {SpheresRules.GetSphereDC(benchUnit.Descriptor,id)}";
                Ink(Panel(row,"Info",.45f,0,1,1,0,0,-4),info,15,MutedInk,TextAlignmentOptions.MidlineRight);
                if(preparing)
                {
                    var edit=CreateRow(root,34,5).transform;
                    AddLayoutElement(Ink(edit,"下次休息后",15,MutedInk).gameObject,minW:82,prefW:82);
                    void Change(int step)
                    {
                        allocation.Adjust(id,step,SpheresRules.GetSpellPoolMax(benchUnit.Descriptor));
                        DrawPlan();
                    }
                    Choice(edit,"-",()=>Change(-1),enabled:next>0,height:34);
                    AddLayoutElement(Ink(edit,next.ToString(),18,TitleInk).gameObject,minW:38,prefW:38);
                    bool add=usable && allocation.Free(cap)>0;
                    Choice(edit,"+",()=>Change(1),enabled:add,height:34);
                    Choice(edit,"分配余量",()=>Change(int.MaxValue),enabled:add,height:34,fixedWidth:98);
                }
                Divider(root);
            }
            if(preparing)Paragraph(root,"调整在下次休息后生效，今日可用魔力保持不变。",15,true);
            else Choice(root,"前往能力工作台",()=>Visit(2),primary:true);
            choices.Reflow();
            DrawPlanDetails(cap);
        }

        private void DrawPlanDetails(int cap)
        {
            var root=preview.Root;
            ClearChildren(root);
            var p=benchPart;
            if(allocation!=null)
            {
                Heading(root,"下次休息后");
                int total=p.GetTotalPendingAllocated();
                Paragraph(root,total>cap?"超出上限 "+(total-cap):"待分配 "+allocation.Free(cap)+" SP",20,true);
                Paragraph(root,$"已分配 {total} / {cap}",15,true);
                Meter(root,total,cap);
                foreach(var id in SphereIds.AllSpheres)
                {
                    int now=p.GetAllocated(id),next=p.GetPendingAllocated(id);
                    if(!learnedSpheres.Contains(id)&&now==0&&next==0)continue;
                    LineItem(root,SphereIds.DisplayName(id),now+" → "+next+(now==next?"":"   "+Signed(next-now)),
                        next>now?JadeInk:next<now?InkAccent:MutedInk);
                }
                if(total==0 && learnedSpheres.Contains(SphereIds.Destruction))
                    Paragraph(root,"分配为零时，休息后将自动把魔力分给破坏魔域。");
                void Restore(bool today)
                {
                    if(allocation.Restore(today,SpheresRules.GetSpellPoolMax(benchUnit.Descriptor)))DrawPlan();
                    else Feedback("魔力上限已变化，无法恢复原方案。");
                }
                var buttons=CreateRow(root,36,5).transform;
                Choice(buttons,"沿用今日分配",()=>Restore(true),enabled:p.HasPendingAllocationChanges());
                Choice(buttons,"撤销本次调整",()=>Restore(false),enabled:allocation.Changed);
            }
            Heading(root,"已掌握天赋");
            if(learnedSpheres.Count>0)
            {
                var tabs=CreateRow(root,34,4).transform;
                foreach(var id in learnedSpheres)
                    Choice(tabs,SphereIds.DisplayName(id).Replace("魔域",""),()=>{selectedSphere=id;DrawPlan();},selectedSphere==id,height:34);
                var d=benchUnit.Descriptor;
                string info="施法等级 "+SpheresRules.GetSphereCasterLevel(d,selectedSphere)+"   ";
                if(selectedSphere==SphereIds.Creation)
                    info+=$"体积上限 {SphereCreation.GetMaxVolumeQuarters(d,SphereCreation.MatWood,larger:false)/4f:0.##} 个小型物体";
                else info+="豁免 DC "+SpheresRules.GetSphereDC(d,selectedSphere);
                Paragraph(root,info);
                var names=new List<string>();
                foreach(var talent in SphereTalentRegistry.AllTalents().Where(t=>t.SphereId==selectedSphere))
                {
                    var feature=talent.GetFeature?.Invoke();
                    if(feature==null||!benchUnit.HasFact(feature))continue;
                    int rank=benchUnit.GetFact(feature)?.GetRank()??1;
                    names.Add(talent.Name+(rank>1?" ×"+rank:""));
                }
                Paragraph(root,names.Count>0?string.Join("、",names.Distinct()):"已掌握基础魔域。");
            }
            else Paragraph(root,"尚未掌握魔域。");
            preview.Reflow();
        }


        private void EditTradition(Action edit)
        {
            if(benchPart.TraditionLocked)return;
            prompt=Prompt.None;
            edit();
            Feedback("");
            DrawTradition();
        }

        private void Trait(Transform parent,string title,string details,bool selected,bool boon,Action toggle)
        {
            if(benchPart.TraditionLocked&&!selected)return;
            var block=Panel(parent,"Trait");
            Stack(block,3,5);
            if(selected)
            {
                var tint=Panel(block,"Tint");
                tint.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().ignoreLayout=true;
                Mark(tint,SphereInk.Mark.Wash);
            }
            if(!benchPart.TraditionLocked)Click(Paint(block,Color.clear,true),()=>EditTradition(toggle));
            var row=Panel(block,"Label");
            AddLayoutElement(row.gameObject,minH:28,prefH:28,flexW:1);
            Mark(Panel(row,"Check",0,0,0,1,0,0,32),SphereInk.Mark.Check).Checked=selected;
            Ink(Panel(row,"Title",0,0,1,1,39,0,-55),title,17,selected?TitleInk:InkPrimary,TextAlignmentOptions.MidlineLeft);
            Ink(Panel(row,"Price",1,0,1,1,-50),boon?"-2":"+1",16,TitleInk,TextAlignmentOptions.MidlineRight);
            Paragraph(block,details).color=MutedInk;
        }

        private void DrawTradition()
        {
            var p=benchPart;
            var d=benchUnit.Descriptor;
            sheetUnit.text=benchUnit.CharacterName+"    施法者等级 "+SpheresRules.GetBaseCasterLevel(d);
            var left=library.Root;
            var mid=choices.Root;
            bool locked=p.TraditionLocked;
            ClearChildren(left);
            ClearChildren(mid);
            Heading(left,"施法方式");
            Crest(left);
            if(locked)
            {
                LineItem(left,"施法主属性",StatName(p.CastingAbility));
                LineItem(left,"属性调整值",Signed(SpheresRules.GetCastingModifier(d)));
                Divider(left);
                Paragraph(left,"魔道源流已锁定。洗点后可重新选择。");
                Choice(left,"总览与准备",()=>Visit(0));
                Choice(left,"能力工作台",()=>Visit(2),primary:true);
            }
            else
            {
                Paragraph(left,"施法主属性");
                var stats=CreateRow(left,36,4).transform;
                foreach(var stat in new[]{StatType.Intelligence,StatType.Wisdom,StatType.Charisma})
                    Choice(stats,StatName(stat),()=>EditTradition(()=>Incanter.SetCastingStat(d,p,stat)),p.CastingAbility==stat);
                Paragraph(left,StatName(p.CastingAbility)+"调整值 "+Signed(SpheresRules.GetCastingModifier(d))).color=MutedInk;
                Paragraph(left,"施法类型");
                var types=CreateRow(left,36,4).transform;
                foreach(var type in new[]{SphereCastingType.Arcane,SphereCastingType.Divine,SphereCastingType.Psychic})
                    Choice(types,TypeName(type),()=>EditTradition(()=>p.SetCastingType(type)),p.GetCastingType()==type);
                Divider(left);
                Heading(left,"源流预设");
                Paragraph(left,"以智力施展奥术，选择语言成分、准备魔法与二阶姿势成分，无优势。");
                Choice(left,"套用标准法师",()=>ShowPrompt(Prompt.Wizard));
            }
            Heading(mid,"通用缺陷");
            Trait(mid,"语言成分","施法会打破潜行。沉默时无法施法。",p.VerbalCasting,false,()=>p.VerbalCasting=!p.VerbalCasting);
            Trait(mid,"准备魔法","休息后按各魔域预先分配的额度施法。",p.PreparedCaster,false,()=>p.PreparedCaster=!p.PreparedCaster);
            Trait(mid,"情绪成分","受恐惧等负面情绪影响时，需用逻辑超魔克服。",p.EmotionalCasting,false,()=>p.EmotionalCasting=!p.EmotionalCasting);
            if(!locked || p.SomaticRank>0)
            {
                LineItem(mid,"姿势成分","+"+p.SomaticRank);
                if(!locked)
                {
                    var ranks=CreateRow(mid,36,5).transform;
                    foreach(int rank in new[]{0,1,2})
                        Choice(ranks,rank==0?"无":rank==1?"一阶":"二阶",()=>EditTradition(()=>p.SomaticRank=rank),p.SomaticRank==rank);
                }
                Paragraph(mid,p.SomaticRank==0?"不受姿势成分限制。":p.SomaticRank==1?
                    "穿着中甲或重甲时，施法可能失败。":"穿着任意护甲或使用盾牌时，施法可能失败。").color=MutedInk;
            }
            if(locked&&p.GetDrawbackCount()==0)Paragraph(mid,"未选择缺陷。");
            Heading(mid,"优势");
            Trait(mid,"愈战愈勇","魔力不超过一半时，施法者等级 +1。耗尽时改为 +2。",p.BoonEmpowered,true,()=>p.BoonEmpowered=!p.BoonEmpowered);
            Trait(mid,"濒死顽强","生命值不超过一半时，施法者等级 +1。不超过四分之一时改为 +2。",p.BoonDeathful,true,()=>p.BoonDeathful=!p.BoonDeathful);
            if(locked&&p.GetBoonCount()==0)Paragraph(mid,"未选择优势。");
            else Paragraph(mid,"两项优势的表现加值取较高者。").color=MutedInk;
            library.Reflow();
            choices.Reflow();
            DrawBalance();
        }

        private void ShowPrompt(Prompt next)
        {
            prompt=next;
            DrawBalance(true);
        }

        private void DrawBalance(bool reset=false)
        {
            var root=preview.Root;
            ClearChildren(root);
            var p=benchPart;
            var d=benchUnit.Descriptor;
            int lv=SpheresRules.GetTotalSphereClassLevel(d);
            int cost=p.GetBoonCount()*2,shortage=cost-p.GetDrawbackCount();
            int free=p.GetUnspentDrawbackCount();
            int bonus=SpheresRules.GetUnspentDrawbackPoolBonus(free,lv);
            int pool=SpheresRules.GetPreviewSpellPoolMax(d);
            sheetPool.text=p.TraditionLocked?"魔力池    "+SpheresRules.GetCurrentSpellPoints(d)+" / "+pool:"预计魔力池    "+pool+" SP";
            if(!p.TraditionLocked && prompt!=Prompt.None)
            {
                bool wizard=prompt==Prompt.Wizard;
                Heading(root,wizard?"替换当前选择":"确认魔道源流");
                Paragraph(root,wizard?"将覆盖当前属性、施法类型、缺陷及优势。套用后仍可调整。":
                    $"{StatName(p.CastingAbility)} · {MethodLabel()}\n缺陷 {p.GetDrawbackCount()} 项，优势 {p.GetBoonCount()} 项，魔力上限 {pool}。锁定后需洗点才能重选。");
                var buttons=CreateRow(root,40,6).transform;
                Choice(buttons,"取消",()=>ShowPrompt(Prompt.None),height:40);
                Choice(buttons,wizard?"确认套用":"确认锁定",ConfirmTradition,primary:true,enabled:wizard||shortage<=0,height:40);
                Divider(root);
            }
            Heading(root,"源流结算");
            LineItem(root,"通用缺陷",p.GetDrawbackCount()+" 项");
            LineItem(root,"优势消耗",cost+" 项");
            LineItem(root,"未兑换",free+" 项");
            LineItem(root,"额外魔力","+"+bonus+" SP",JadeInk);
            Divider(root);
            Paragraph(root,(p.TraditionLocked?"魔力上限 ":"预计上限 ")+pool+" SP",21,true);
            Paragraph(root,$"等级 {lv}    属性 {Signed(SpheresRules.GetCastingModifier(d))}    缺陷 +{bonus}",15,true);
            if(!p.TraditionLocked && prompt==Prompt.None)
            {
                Paragraph(root,shortage>0?$"还缺 {shortage} 项通用缺陷。每项优势消耗两项缺陷。":"锁定后即可施法。若要重选源流，需先洗点。").color=shortage>0?InkAccent:MutedInk;
                Choice(root,"锁定魔道源流",()=>ShowPrompt(Prompt.Lock),primary:true,enabled:shortage<=0,height:44);
            }
            Divider(root);
            Choice(root,"缺陷与额外魔力对照",()=>{showBonusTable=!showBonusTable;DrawBalance();},showBonusTable);
            if(showBonusTable)
            {
                Paragraph(root,"按当前域法总等级计算，每项优势消耗两项通用缺陷。");
                for(int n=0;n<=5;n++)
                    LineItem(root,n==5?"5 项及以上":n+" 项","+"+SpheresRules.GetUnspentDrawbackPoolBonus(n,lv)+" SP",n==free?JadeInk:MutedInk);
                Paragraph(root,"按等级 L 计算并向下取整\n1 项   1 + L/6\n2 项   1 + L/3\n3 项   (L+1)/2\n4 项   1 + 2L/3\n5 项及以上   L");
            }
            preview.Reflow(reset);
        }

        private void ConfirmTradition()
        {
            var p=benchPart;
            if(p.TraditionLocked)return;
            var d=benchUnit.Descriptor;
            if(prompt==Prompt.Wizard)
            {
                EditTradition(()=>{
                    Incanter.SetCastingStat(d,p,StatType.Intelligence);
                    p.ApplyWizardStandardPreset();
                });
                Feedback("已套用标准法师预设。");
                return;
            }
            if(prompt!=Prompt.Lock||p.GetDrawbackCount()<2*p.GetBoonCount())return;
            prompt=Prompt.None;
            p.TraditionLocked=true;
            p.ResetOnRest(SpheresRules.GetSpellPoolMax(d));
            if(SpheresCore.SpellPoolResource!=null && d.Resources!=null)d.Resources.Restore(SpheresCore.SpellPoolResource);
            Feedback("魔道源流已锁定并生效。");
            Refresh(true);
        }
    }
}
