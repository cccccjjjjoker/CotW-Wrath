using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items.Weapons;
using Kingmaker.Enums;
using Kingmaker.UnitLogic.Abilities;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CallOfTheWild.Wrath.Prototype
{
    internal static class SphereWorkbenchLogic
    {
        // Reusing the current blueprint remains valid even when the template is full.
        internal static int FindSlot(int capacity, IEnumerable<int> occupied, int existing)
        {
            if(existing>=0 && existing<capacity)return existing;
            var slots=new HashSet<int>(occupied);
            for(int i=0;i<capacity;i++) if(!slots.Contains(i))return i;
            return -1;
        }

        internal static int ActionStep(int step, uint mask, uint quicken, uint heighten, bool strike)
        {
            uint active=mask & ~heighten;
            if(active==0)return Math.Max(1,step);
            int extra=0;
            while(active!=0){active &= active-1;extra++;}
            if((mask&quicken)!=0)extra-=3;
            return Math.Max(strike?3:1,Math.Min(4,step+extra));
        }

        internal static string SideLabel(string side) => side=="Both"?"不分敌我":side=="Enemy"?"敌人":side=="Ally"?"盟友":"";

        internal static string Bombardment(bool trained,int count,int step,bool weapon)
        {
            if(!trained)return "未掌握精准轰炸";
            if(count!=1)return "精准轰炸需要投落单件";
            if(step!=3)return "精准轰炸需要标准动作";
            return weapon?"精准轰炸可视作攻击动作":"精准轰炸还需对目标的常规 AC 进行攻击检定";
        }

        internal static string FormatBill(int core,int extra) =>
            extra==0 ? $"每次施法    {core} SP" : $"能力 {core} ＋ 超魔 {extra}    共 {core+extra} SP";
    }

    internal sealed partial class SpheresServicePagePCView
    {
        private int AvailableSlot(out int used,out int capacity)
        {
            string sphere=provider.SphereId;
            string template=recipe.TemplateKey;
            capacity=provider.GetCustomSlotCount(template);
            bool Same(RegisteredSphereSpell entry)
            {
                var r=entry.GetEffectiveRecipe();
                return r.SphereId==sphere && r.TemplateKey==template;
            }
            var taken=benchPart.RegisteredSpells.Where(Same).Select(e=>e.SlotIndex).Distinct().ToArray();
            used=taken.Length;
            return SphereWorkbenchLogic.FindSlot(capacity,taken,draft.Entry!=null && Same(draft.Entry)?draft.Entry.SlotIndex:-1);
        }

        private int DraftActionStep()
        {
            var key=recipe.TemplateKey;
            bool full=provider.IsFullRound(benchUnit.Descriptor,recipe);
            int step=full?4:3;
            if(key=="EnergyAura"&&!recipe.HasFlag("GatherEnergy"))step=2;
            if(key=="Rebuff"&&recipe.HasFlag("RebuffSwift"))step=1;
            if(recipe.HasFlag("InstantGuard"))step=1;
            step=SphereWorkbenchLogic.ActionStep(step,recipe.MetamagicMask,(uint)Metamagic.Quicken,
                (uint)Metamagic.Heighten,key=="EnergyStrike");
            return step;
        }

        private void Diagram(RectTransform parent)
        {
            var desc=benchUnit.Descriptor;
            string key=recipe.TemplateKey;
            float radius=0;
            string side="",scope="";
            bool centered=false;
            if(key==SphereCreation.TemplateAcidSplash)
            {
                if(recipe.HasFlag("AcidSplashGround"))radius=recipe.HasFlag("Larger")?10:5;
                scope=radius>0?"酸池":"单个目标";
            }
            else if(key==SphereCreation.TemplateGas)
            {
                int cap=SphereCreation.GetMaxGasRadiusFeet(desc,recipe.HasFlag("Larger"));
                radius=int.TryParse(recipe.GetSelection("GasRadius"),out int selected)?Math.Min(cap,selected):cap;
                scope="气体";
            }
            else if(key==SphereCreation.TemplateAlterBurst||recipe.HasFlag("AlterBurstMode"))
            {
                radius=recipe.HasFlag("BurstWide")?20:10;
                side=SphereRuntime.Side(recipe,false);
                if(side=="")scope="地面尖刺";
                else
                {
                    centered=true;
                    scope=SphereCreation.HasDistantCreation(desc)?"指定中心":"以自身为中心";
                }
            }
            else if(key=="EnhanceMass")
            {
                radius=SphereEnhancement.GetMassRadius(provider.GetCustomSlotBlueprint(key,0),
                    recipe.HasMetamagic(Metamagic.Reach),null,desc).Value;
                centered=true;
                side=SphereRuntime.Side(recipe,true);
                scope="群体结附";
            }
            else if(recipe.HasFlag("MassAegis"))
            {
                radius=SphereProtection.GetAegisRangeFeet(desc);
                centered=true; side="Ally"; scope="群体护符";
            }
            else if(key=="Enhance"){scope="单个目标";side="";}
            else return;
            var rect=Panel(parent,"Range");
            AddLayoutElement(rect.gameObject,minH:94,prefH:94,flexW:1);
            var ink=Mark(rect,SphereInk.Mark.Compass);
            ink.Radius=radius;ink.Centered=centered;ink.Side=side;
            if(centered && side!="")scope+=" · "+SphereWorkbenchLogic.SideLabel(side);
            if(radius>0)scope+=$" · 半径 {radius:0} 尺";
            Paragraph(parent,scope,15,true);
        }

        private void DrawPreview(bool reset)
        {
            var root=preview.Root;
            ClearChildren(root);
            var banner=Panel(root,"Medallion");
            AddLayoutElement(banner.gameObject,minH:70,prefH:70,flexW:1);
            Mark(Panel(banner,"Left",0,.5f,.5f,.5f,5,-3,-42,3),SphereInk.Mark.Rule);
            Mark(Panel(banner,"Right",.5f,.5f,1,.5f,42,-3,-5,3),SphereInk.Mark.Rule);
            Emblem(Panel(banner,"Frame",.5f,.5f,.5f,.5f,-32,-32,32,32),provider.GetIcon(recipe),
                recipe.BorderIndex,recipe.BorderColorIndex);
            previewName=Paragraph(root,draft.Name,21,true);
            Diagram(root);
            Divider(root);
            int step=DraftActionStep();
            Paragraph(root,"施法动作    "+SpheresRules.DescribeActionStep(step),16);
            if(recipe.MetamagicMask!=0)Paragraph(root,"超魔    "+SpheresRules.FormatMetamagicMask(recipe.MetamagicMask));
            var desc=benchUnit.Descriptor;
            if(recipe.TemplateKey==SphereCreation.TemplateAcidSplash)
            {
                int cl=Math.Max(1,SpheresRules.GetSphereCasterLevel(desc,SphereIds.Creation));
                Paragraph(root,"强酸覆盖    每轮 "+SphereCreation.GetAcidSplashDiceCount(cl)+"d6 酸蚀");
                if(recipe.HasFlag("AcidSplashGround"))
                    Paragraph(root,"地面酸池    进入或每轮另计 1d6 酸蚀");
                Paragraph(root,"持续上限    "+(recipe.HasFlag("Lengthened")?cl*10+" 分钟":cl+" 轮"));
                Paragraph(root,"反射豁免可免除覆盖，每轮可再次尝试清除。"+
                    (recipe.HasFlag("AcidSplashGround")?"酸池仍会生成。身覆强酸且站在池内时，两项伤害分别结算。":""),14).color=MutedInk;
            }
            else
            {
                if(recipe.TemplateKey==SphereCreation.TemplateDropObject || recipe.TemplateKey==SphereCreation.TemplateDropWeapon)
                {
                    bool weapon=recipe.TemplateKey==SphereCreation.TemplateDropWeapon;
                    var material=recipe.GetSelection("Material",SphereCreation.MatWood);
                    bool larger=recipe.HasFlag("Larger");
                    int count;
                    if(weapon)
                    {
                        BlueprintItemWeapon wp=null;
                        if(Enum.TryParse(recipe.GetSelection("WeaponCategory","Quarterstaff"),out WeaponCategory cat)
                           && SpiritWeaponForms.NativeItems.TryGetValue(cat,out string guid))
                            wp=ResourcesLibrary.TryGetBlueprint<BlueprintItemWeapon>(BlueprintGuid.Parse(guid));
                        count=SphereCreation.ResolveDropWeaponCount(desc,wp,material,larger,recipe);
                    }
                    else count=SphereCreation.ResolveDropObjectSizeAndCount(desc,recipe,material,
                        SphereCreation.GetEffectiveCL(desc,material),larger).Count;
                    Paragraph(root,"投落 "+count+" 件 · "+SphereWorkbenchLogic.Bombardment(
                        SphereCreation.HasPrecisionBombardment(desc),count,step,weapon),15).color=TitleInk;
                }
                if(recipe.HasFlag("NaturalWeapon"))
                    Paragraph(root,"肉体强化同时强化所有天生武器及徒手打击。",15).color=TitleInk;
                // Keep each provider's live CL, targeting and equipment calculations.
                var text=provider.DescribeRecipe(desc,recipe)??"";
                text=Regex.Replace(text,@"消耗[：:]\s*(\d+)\s*SP","能力消耗 $1 SP");
                Paragraph(root,text.Replace(" ｜ ","\n").Replace(" | ","\n"));
                if(provider.SphereId==SphereIds.Enhancement)
                    Paragraph(root,"持续    "+SphereEnhancement.DescribeDuration(desc,recipe,
                        Math.Max(1,SpheresRules.GetSphereCasterLevel(desc,SphereIds.Enhancement))));
            }
            preview.Reflow(reset);
            DrawActions();
        }

        private void DrawActions()
        {
            ClearChildren(actions);
            int slot=AvailableSlot(out int used,out int capacity);
            int cost=provider.CalculateCost(benchUnit.Descriptor,recipe);
            int extra=SpheresRules.CalculateMetamagicMaskExtraSp(benchUnit.Descriptor,recipe.MetamagicMask);
            bool editing=draft.Entry!=null;
            Mark(Panel(actions,"Rule",0,1,1,1,0,-6,0,0),SphereInk.Mark.Rule);
            Ink(Panel(actions,"SP",0,1,1,1,0,-39,0,-6),SphereWorkbenchLogic.FormatBill(cost,extra),17,TitleInk);
            string issue=string.IsNullOrWhiteSpace(draft.Name)?"请填写法术名称":
                slot<0?"模板已满，请编辑已录入的法术":
                provider.GetCustomSlotBlueprint(recipe.TemplateKey,slot)==null?"缺少能力蓝图，无法录入":
                SpheresCore.SpheresSpellbook==null?"未找到魔域法术书":"";
            var title=recipe.TemplateKey=="EnhanceMass"?"群体结附":draft.Pattern.Title;
            Ink(Panel(actions,"Capacity",0,1,1,1,0,-68,0,-38),removePending?"确定从法术书移除原法术？":
                issue.Length>0?issue:$"{title}    已录入 {used} / {capacity}",15,issue.Length==0?MutedInk:TitleInk);
            Choice(Panel(actions,"Commit",0,0,1,0,3,42,-3,85),removePending?"确认移除":editing?"保存修改":"录入法术书",
                ()=>{if(removePending)Remove();else Save();},primary:true,enabled:removePending||issue.Length==0,height:43);
            Choice(Panel(actions,"Restore",0,0,editing?.52f:1,0,3,2,-3,36),removePending?"取消":editing?"还原原稿":"还原默认设置",
                ()=>{
                    if(removePending){removePending=false;DrawActions();return;}
                    var p=draft.Entry==null?draft.Pattern:FindPattern(draft.Entry.GetEffectiveRecipe());
                    if(p!=null) SelectPattern(p,draft.Entry,true);
                });
            if(editing && !removePending)
                Choice(Panel(actions,"Delete",.52f,0,1,0,3,2,-3,36),"移除法术",()=>{removePending=true;DrawActions();});
        }

        private void Save()
        {
            var d=draft;
            var old=d.Entry;
            if(string.IsNullOrWhiteSpace(d.Name)||old!=null&&!benchPart.RegisteredSpells.Contains(old))return;
            int slot=AvailableSlot(out _,out _);
            if(slot<0){DrawActions();return;}
            string key=recipe.TemplateKey,sphere=provider.SphereId;
            if(!SpheresRules.UpdateCustomSpellInBook(benchUnit,old,d.Circle,d.Name.Trim(),provider,recipe))
            {
                Feedback("录入失败，请检查魔域法术书和可用模板。草稿已保留。");
                return;
            }
            var entry=benchPart.RegisteredSpells.FirstOrDefault(x=>x.SlotIndex==slot&&
                x.GetEffectiveRecipe().SphereId==sphere&&x.GetEffectiveRecipe().TemplateKey==key);
            if(entry==null){Feedback("未能定位录入记录，请重新打开工作台核对法术书。");return;}
            if(old!=null)session.Edits.Remove(old);else session.Drafts.Remove(d.Pattern.Id);
            ChangeList(true);
            SelectPattern(d.Pattern,entry,true);
            Feedback($"已保存「{entry.CustomName}」至魔域法术书 {entry.Circle} 环。");
        }

        private void Remove()
        {
            var e=draft.Entry;
            if(e==null||!benchPart.RegisteredSpells.Contains(e)||SpheresCore.SpheresSpellbook==null)return;
            SpheresRules.UnregisterCustomSpellFromBook(benchUnit,e);
            session.Edits.Remove(e);
            var next=benchPart.RegisteredSpells.FirstOrDefault(x=>FindPattern(x.GetEffectiveRecipe())!=null);
            if(next==null)SelectPattern(patterns[0]);
            else SelectPattern(FindPattern(next.GetEffectiveRecipe()),next);
            Feedback("已从法术书移除「"+e.CustomName+"」。");
        }
    }
}
