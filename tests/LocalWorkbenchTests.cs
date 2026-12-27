using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
public static class LocalWorkbenchTests
{
public enum Metamagic { Quicken=4,Heighten=8 }
internal static class SphereIds { public const string Destruction="destruction"; }
public class DestructionBlastPreset {public string ShapeId="Ray", BlastType1="",BlastType2=""; public bool EnhanceDamage=false,GatherEnergy=false,ExpandOrb=false; public DestructionBlastPreset Clone()=>(DestructionBlastPreset)MemberwiseClone();}
internal class UnitPartSpheres {internal List<RegisteredSphereSpell> RegisteredSpells=new List<RegisteredSphereSpell>();internal void EnsurePresets(){}}
internal class UnitEntityData
{
 internal UnitEntityData Descriptor=>this;
 internal UnitPartSpheres Part=new UnitPartSpheres();
 internal FakeBook Book=new FakeBook();
 internal T Ensure<T>()=>(T)(object)Part;
 internal T Get<T>()=>(T)(object)Part;
 internal void DemandSpellbook(object o){}
 internal FakeBook GetSpellbook(object o)=>Book;
}
internal class BP { public string AssetGuid; }
internal class AbilityData { public BP Blueprint;public int Level;public AbilityData(BP b, FakeBook sb,int c){Blueprint=b;Level=c;} }
internal class FakeBook {
 public bool FailNext=false;
 public List<AbilityData> Entries=new List<AbilityData>();
 public AbilityData AddKnown(int ring,BP b,bool x){
  if(FailNext){FailNext=false;return null;}
  var d=new AbilityData(b,this,ring); Entries.Add(d);return d;
 }
 public bool IsKnown(BP bp)=>Entries.Any(a=>a.Blueprint==bp);
 public void RemoveSpell(BP b)=>Entries.RemoveAll(a=>a.Blueprint==b);
 public IEnumerable<AbilityData> GetKnownSpells(int c)=>Entries.Where(d=>d.Level==c);
}
internal static class SpheresCore {public static object SpheresSpellbook=new object();}
internal static class SphereDestruction { public static BP GetCustomSlotBlueprint(string k,int i)=>null; }
internal static class SphereWorkbenchRegistry {public static ISphereWorkbenchProvider P=new ISphereWorkbenchProvider();public static ISphereWorkbenchProvider GetProvider(string id)=>P;}
internal class ISphereWorkbenchProvider {
 public string SphereId="creation", DisplayName="创造";
 public int GetCustomSlotCount(string k)=>4;
 Dictionary<string,BP> entries=new Dictionary<string,BP>();
 public BP GetCustomSlotBlueprint(string k,int i){
  if(k=="Missing")return null;
  string id=k+"-"+i;
  if(!entries.ContainsKey(id))entries[id]=new BP{AssetGuid=id};
  return entries[id];
 }
 public void NormalizeRecipe(UnitEntityData u,SphereAbilityRecipe r){r.SphereId=SphereId;}
}
internal class WorkbenchTemplateOption {public string Key="", Label="";}
internal interface ISpellBookCustomSpell {void AddSpellHandler(AbilityData d);void RemoveSpellHandler(AbilityData d);}
internal static class EventBus {public static void RaiseEvent<T>(Action<T> a){}}
static void NotifySpellbookAndActionBar(UnitEntityData u){}
static void ApplyRecipeMetamagic(AbilityData d,SphereAbilityRecipe r){}
public sealed class SphereAbilityRecipe
    {
        public string SphereId = SphereIds.Destruction;
        public string TemplateKey = "Ray";
        public int BorderIndex = 0;
        public int BorderColorIndex = 0;
        public uint MetamagicMask = 0;
        public Dictionary<string, string> Selections = new Dictionary<string, string>();
        public HashSet<string> Flags = new HashSet<string>();

        public bool HasMetamagic(Metamagic metamagic)
            => metamagic != 0 && (MetamagicMask & (uint)metamagic) != 0;

        public void SetMetamagic(Metamagic metamagic, bool enabled)
        {
            if (metamagic == 0) return;
            if (enabled) MetamagicMask |= (uint)metamagic;
            else MetamagicMask &= ~(uint)metamagic;
        }

        public string GetSelection(string key, string defaultValue = "")
        {
            if (Selections == null || string.IsNullOrEmpty(key)) return defaultValue;
            return Selections.TryGetValue(key, out var val) && val != null ? val : defaultValue;
        }

        public void SetSelection(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (Selections == null) Selections = new Dictionary<string, string>();
            Selections[key] = value ?? "";
        }

        public bool HasFlag(string flag)
        {
            return Flags != null && !string.IsNullOrEmpty(flag) && Flags.Contains(flag);
        }

        public void SetFlag(string flag, bool enabled)
        {
            if (string.IsNullOrEmpty(flag)) return;
            if (Flags == null) Flags = new HashSet<string>();
            if (enabled) Flags.Add(flag);
            else Flags.Remove(flag);
        }

        public SphereAbilityRecipe Clone()
        {
            return new SphereAbilityRecipe
            {
                SphereId = SphereId,
                TemplateKey = TemplateKey,
                BorderIndex = BorderIndex,
                BorderColorIndex = BorderColorIndex,
                MetamagicMask = MetamagicMask,
                Selections = Selections != null
                    ? new Dictionary<string, string>(Selections)
                    : new Dictionary<string, string>(),
                Flags = Flags != null
                    ? new HashSet<string>(Flags)
                    : new HashSet<string>()
            };
        }
    }
public sealed class RegisteredSphereSpell
    {
        public string BlueprintGuid = "";
        public string SphereId = SphereIds.Destruction;
        public string TemplateKey = "";
        public string ShapeId = "Ray";
        public int SlotIndex = 0;
        public int Circle = 1; // 0..10
        public string CustomName = "破坏轰击";
        public DestructionBlastPreset Preset = new DestructionBlastPreset();
        public SphereAbilityRecipe Recipe;

        public SphereAbilityRecipe GetEffectiveRecipe()
        {
            if (Recipe != null) return Recipe;
            var p = Preset ?? new DestructionBlastPreset();
            string shape = !string.IsNullOrEmpty(TemplateKey) ? TemplateKey : (!string.IsNullOrEmpty(ShapeId) ? ShapeId : p.ShapeId);
            var r = new SphereAbilityRecipe
            {
                SphereId = string.IsNullOrEmpty(SphereId) ? SphereIds.Destruction : SphereId,
                TemplateKey = string.IsNullOrEmpty(shape) ? "Ray" : shape
            };
            r.SetSelection("BlastType1", string.IsNullOrEmpty(p.BlastType1) ? "Bludgeoning" : p.BlastType1);
            r.SetSelection("BlastType2", p.BlastType2 ?? "");
            r.SetFlag("EnhanceDamage", p.EnhanceDamage);
            r.SetFlag("GatherEnergy", p.GatherEnergy);
            r.SetFlag("ExpandOrb", p.ExpandOrb);
            return r;
        }

        public RegisteredSphereSpell Clone()
        {
            return new RegisteredSphereSpell
            {
                BlueprintGuid = BlueprintGuid,
                SphereId = SphereId,
                TemplateKey = TemplateKey,
                ShapeId = ShapeId,
                SlotIndex = SlotIndex,
                Circle = Circle,
                CustomName = CustomName,
                Preset = Preset != null ? Preset.Clone() : new DestructionBlastPreset(),
                Recipe = Recipe != null ? Recipe.Clone() : null
            };
        }
    }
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
private sealed class Session
        {
            internal readonly Dictionary<string,Draft> Drafts=new Dictionary<string,Draft>();
            internal readonly Dictionary<RegisteredSphereSpell,Draft> Edits=new Dictionary<RegisteredSphereSpell,Draft>();
            internal readonly HashSet<string> Folded=new HashSet<string>();
            internal Draft Current;
            internal bool Book;
            internal string Search="";
        }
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
internal static bool RegisterCustomSpellToBook(UnitEntityData unit, int circle, string customName, ISphereWorkbenchProvider provider, SphereAbilityRecipe draft)
        {
            if (unit?.Descriptor == null || provider == null || draft == null || SpheresCore.SpheresSpellbook == null) return false;
            circle = Math.Max(0, Math.Min(10, circle));
            var part = unit.Ensure<UnitPartSpheres>();
            part.EnsurePresets();

            var normalized = draft.Clone();
            provider.NormalizeRecipe(unit.Descriptor, normalized);
            string templateKey = string.IsNullOrEmpty(normalized.TemplateKey) ? "Ray" : normalized.TemplateKey;
            int maxSlots = provider.GetCustomSlotCount(templateKey);
            int freeSlot = SphereWorkbenchLogic.FindSlot(maxSlots, part.RegisteredSpells.Where(r =>
            {
                var er = r.GetEffectiveRecipe();
                return er.SphereId == provider.SphereId && er.TemplateKey == templateKey;
            }).Select(r => r.SlotIndex), -1);
            if (freeSlot < 0) return false;

            var bp = provider.GetCustomSlotBlueprint(templateKey, freeSlot);
            if (bp == null) return false;

            unit.Descriptor.DemandSpellbook(SpheresCore.SpheresSpellbook);
            var sb = unit.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (sb == null) return false;

            var entry = new RegisteredSphereSpell
            {
                BlueprintGuid = bp.AssetGuid.ToString(),
                SphereId = provider.SphereId,
                TemplateKey = templateKey,
                ShapeId = templateKey,
                SlotIndex = freeSlot,
                Circle = circle,
                CustomName = string.IsNullOrWhiteSpace(customName) ? provider.DisplayName : customName.Trim(),
                Recipe = normalized
            };
            part.RegisteredSpells.Add(entry);
            sb.RemoveSpell(bp);
            var addedData = sb.AddKnown(circle, bp, true);
            if (addedData == null && !sb.IsKnown(bp))
            {
                part.RegisteredSpells.Remove(entry);
                return false;
            }
            if (addedData != null)
                ApplyRecipeMetamagic(addedData, normalized);
            EventBus.RaiseEvent<ISpellBookCustomSpell>(h => h.AddSpellHandler(addedData ?? new AbilityData(bp, sb, circle)));
            NotifySpellbookAndActionBar(unit.Descriptor);
            return true;
        }
internal static bool UpdateCustomSpellInBook(
            UnitEntityData unit,
            RegisteredSphereSpell existing,
            int circle,
            string customName,
            ISphereWorkbenchProvider provider,
            SphereAbilityRecipe draft)
        {
            if (existing == null)
                return RegisterCustomSpellToBook(unit, circle, customName, provider, draft);
            if (unit?.Descriptor == null || provider == null || draft == null || SpheresCore.SpheresSpellbook == null) return false;

            circle = Math.Max(0, Math.Min(10, circle));
            var normalized = draft.Clone();
            provider.NormalizeRecipe(unit.Descriptor, normalized);
            string newTemplateKey = string.IsNullOrEmpty(normalized.TemplateKey) ? "Ray" : normalized.TemplateKey;
            var oldRecipe = existing.GetEffectiveRecipe();

            if (oldRecipe.SphereId == provider.SphereId && oldRecipe.TemplateKey == newTemplateKey)
            {
                var bp = provider.GetCustomSlotBlueprint(newTemplateKey, existing.SlotIndex);
                if (bp == null) return false;
                unit.Descriptor.DemandSpellbook(SpheresCore.SpheresSpellbook);
                var sb = unit.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
                if (sb == null) return false;

                int oldCircle = existing.Circle;
                var before = existing.Clone();
                existing.Circle = circle;
                existing.CustomName = string.IsNullOrWhiteSpace(customName) ? provider.DisplayName : customName.Trim();
                existing.Recipe = normalized;
                existing.TemplateKey = newTemplateKey;
                existing.ShapeId = newTemplateKey;

                if (oldCircle != circle || !sb.IsKnown(bp))
                {
                    sb.RemoveSpell(bp);
                    var addedData = sb.AddKnown(circle, bp, true);
                    if (addedData == null && !sb.IsKnown(bp))
                    {
                        existing.Circle = oldCircle;
                        existing.CustomName = before.CustomName;
                        existing.Recipe = before.Recipe;
                        existing.TemplateKey = before.TemplateKey;
                        existing.ShapeId = before.ShapeId;
                        var restored = sb.AddKnown(oldCircle, bp, true);
                        if (restored != null) ApplyRecipeMetamagic(restored, oldRecipe);
                        NotifySpellbookAndActionBar(unit.Descriptor);
                        return false;
                    }
                    if (addedData != null)
                        ApplyRecipeMetamagic(addedData, normalized);
                    EventBus.RaiseEvent<ISpellBookCustomSpell>(h => h.RemoveSpellHandler(new AbilityData(bp, sb, oldCircle)));
                    EventBus.RaiseEvent<ISpellBookCustomSpell>(h => h.AddSpellHandler(addedData ?? new AbilityData(bp, sb, circle)));
                }
                else
                {
                    var known = sb.GetKnownSpells(circle).FirstOrDefault(a => a?.Blueprint == bp);
                    if (known != null)
                        ApplyRecipeMetamagic(known, normalized);
                }
                NotifySpellbookAndActionBar(unit.Descriptor);
                return true;
            }

            // A change of template needs a different blueprint. Reserve it before
            // removing the source: a failed registration must not lose its slot.
            if (!RegisterCustomSpellToBook(unit, circle, customName, provider, normalized))
                return false;
            UnregisterCustomSpellFromBook(unit, existing);
            return true;
        }
internal static void UnregisterCustomSpellFromBook(UnitEntityData unit, RegisteredSphereSpell entry)
        {
            if (unit?.Descriptor == null || entry == null || SpheresCore.SpheresSpellbook == null) return;
            var part = unit.Get<UnitPartSpheres>();
            if (part == null) return;
            part.RegisteredSpells.Remove(entry);
            var recipe = entry.GetEffectiveRecipe();
            var provider = SphereWorkbenchRegistry.GetProvider(recipe.SphereId);
            var bp = provider?.GetCustomSlotBlueprint(recipe.TemplateKey, entry.SlotIndex)
                     ?? SphereDestruction.GetCustomSlotBlueprint(entry.ShapeId, entry.SlotIndex);
            var sb = unit.Descriptor.GetSpellbook(SpheresCore.SpheresSpellbook);
            if (bp != null && sb != null)
            {
                sb.RemoveSpell(bp);
                EventBus.RaiseEvent<ISpellBookCustomSpell>(h => h.RemoveSpellHandler(new AbilityData(bp, sb, entry.Circle)));
                NotifySpellbookAndActionBar(unit.Descriptor);
            }
        }
internal static string Side(SphereAbilityRecipe r, bool mass)
        {
            if (r == null || !r.HasFlag(mass ? "Mass" : "AlterBurstMode")) return "";
            return mass ? (r.HasFlag("MassBoth") ? "Both" : r.HasFlag("MassEnemies") ? "Enemy" : "Ally")
                        : r.GetSelection("BurstTargetFilter", "Both");
        }
internal static void SetSide(SphereAbilityRecipe r, bool mass, string side)
        {
            r.SetFlag(mass ? "Mass" : "AlterBurstMode", side != "");
            if (mass)
            {
                r.SetFlag("MassBoth", side == "Both");
                r.SetFlag("MassEnemies", side == "Enemy");
            }
            else r.SetSelection("BurstTargetFilter", side == "" ? "Both" : side);
        }

public static int Run(){
 int tests=0;
 void Check(bool b){if(!b)throw new Exception("workbench failure at "+tests);tests++;}
 var p=SphereWorkbenchRegistry.P;
 var a=new UnitEntityData();var b=new UnitEntityData();
 var sessions=new ConditionalWeakTable<UnitEntityData,Session>();
 Session SessionFor(UnitEntityData u)=>sessions.GetValue(u,_=>new Session());
 var r=new SphereAbilityRecipe{TemplateKey="Acid"};
 var key=new Pattern{Provider=p,Option=new WorkbenchTemplateOption{Key="Acid",Label="泼酸"}};
 var d=new Draft{Recipe=r,Name="主手武器",Circle=1,Pattern=key,Entry=null};
 var s=SessionFor(a);s.Book=false;s.Current=d;s.Drafts[key.Id]=d;
 Check(SessionFor(b).Current==null && !SessionFor(b).Drafts.ContainsKey(key.Id));
 Check(SessionFor(a).Current.Name=="主手武器" && SessionFor(a).Drafts[key.Id].Pattern.Title=="泼酸");
 for(int cap=4;cap<=8;cap+=4){
  for(int bits=0;bits<1<<cap;bits++){
   var used=Enumerable.Range(0,cap).Where(i=>(bits&(1<<i))!=0).ToList();
   var free=Enumerable.Range(0,cap).Except(used).DefaultIfEmpty(-1).First();
   Check(SphereWorkbenchLogic.FindSlot(cap,used,-1)==free);
   foreach(var i in used)Check(SphereWorkbenchLogic.FindSlot(cap,used,i)==i);
  }
 }
 for(int i=0;i<4;i++)Check(RegisterCustomSpellToBook(a,1,"酸池"+i,p,r));
 var spells=a.Part.RegisteredSpells;var first=spells[0];
 Check(!RegisterCustomSpellToBook(a,2,"extra",p,r) && spells.Count==4);
 Check(UpdateCustomSpellInBook(a,first,10,"更新",p,r) && spells.Count==4 && first.Circle==10);
 a.Book.FailNext=true;
 Check(!UpdateCustomSpellInBook(a,first,3,"错误",p,r) && first.Circle==10 && first.CustomName=="更新" && a.Book.Entries.Any(x=>x.Level==10));
 var gas=new SphereAbilityRecipe{TemplateKey="Gas"};
 Check(RegisterCustomSpellToBook(a,1,"气体",p,gas));
 var old=spells.Last();
 Check(!UpdateCustomSpellInBook(a,old,1,"full",p,r) && spells.Contains(old) && spells.Count==5);
 r.TemplateKey="Missing";
 Check(!UpdateCustomSpellInBook(a,old,1,"bad",p,r)&&spells.Contains(old));
 r.TemplateKey="Drop";
 a.Book.FailNext=true;
 Check(!UpdateCustomSpellInBook(a,old,7,"fail",p,r)&&spells.Contains(old)&&spells.Count==5&&a.Book.Entries.Count==5);
 Check(UpdateCustomSpellInBook(a,old,7,"造物",p,r)&&!spells.Contains(old)&&spells.Count==5&&a.Book.Entries.Count==5);
 Check(spells.Last().CustomName=="造物" && spells.Last().SlotIndex==0);
 r.SetFlag("SingleDrop",true);
 Check(!spells.Last().Recipe.HasFlag("SingleDrop"));
 UnregisterCustomSpellFromBook(a,spells.Last());
 Check(spells.Count==4 && a.Book.Entries.Count==4);
 foreach(bool mass in new[]{true,false})foreach(string side in new[]{"Enemy","Ally","Both",""}){
  SetSide(r,mass,side);Check(Side(r,mass)==side);
  Check((SphereWorkbenchLogic.SideLabel(side)!="")==(side!=""));
 }
 foreach(int step in new[]{1,2,3,4})for(uint mask=0;mask<16;mask++){
  int extra=((mask&1)>0?1:0)+((mask&2)>0?1:0)-((mask&4)>0?2:0);
  Check(SphereWorkbenchLogic.ActionStep(step,mask,4,8,false)==Math.Min(4,Math.Max(1,step+extra)));
 }
 Check(SphereWorkbenchLogic.ActionStep(3,4,4,8,true)==3);
 Check(SphereWorkbenchLogic.FormatBill(3,4).Contains("7 SP"));
 Check(SphereWorkbenchLogic.Bombardment(true,1,3,true).Contains("可视"));
 Check(SphereWorkbenchLogic.Bombardment(true,1,3,false).Contains("AC"));
 Check(SphereWorkbenchLogic.Bombardment(true,2,3,true).Contains("单件"));
 Check(SphereWorkbenchLogic.Bombardment(true,1,1,true).Contains("标准"));
 Check(SphereWorkbenchLogic.Bombardment(false,1,3,true).Contains("未掌握"));
 return tests;
}
}
