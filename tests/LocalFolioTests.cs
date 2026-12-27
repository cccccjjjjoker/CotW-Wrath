using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using BlueprintGuid=System.String;
public class LocalFolioTests {
enum StatType { Intelligence, Wisdom, Charisma }
enum SphereCastingType { Arcane, Divine, Psychic }
internal static class SphereIds
    {
        internal const string Destruction = "Destruction";
        internal const string Enhancement = "Enhancement";
        internal const string Creation = "Creation";
        internal const string Protection = "Protection";
        internal const string General = "General";

        internal static readonly string[] AllSpheres = { Destruction, Enhancement, Creation, Protection, General };

        internal static string DisplayName(string sphereId)
        {
            switch (sphereId)
            {
                case Destruction: return "破坏魔域";
                case Enhancement: return "附魔魔域";
                case Creation: return "创造魔域";
                case Protection: return "守护魔域";
                case General: return "通用能力与专长";
                default: return sphereId ?? "未知魔域";
            }
        }
    }

class UnitPartSpheres {
public object Owner=new object();
public bool TraditionLocked = false;
        public StatType CastingAbility = StatType.Intelligence;
        public bool IsArcane = true;
        public SphereCastingType? CastingType = null;
        public bool VerbalCasting = true;
        public int SomaticRank = 2;          // 0, 1, 2
        public bool PreparedCaster = true;
        public bool EmotionalCasting = false;
        public bool BoonEmpowered = false;
        public bool BoonDeathful = false;

        // Prepared SP allocations (active until next rest vs pending for next rest)
        public Dictionary<string, int> PreparedAllocations = new Dictionary<string, int>();
        public Dictionary<string, int> PendingPreparedAllocations = null;
        public Dictionary<string, int> PreparedSpent = new Dictionary<string, int>();

        public SphereCastingType GetCastingType()
        {
            if (CastingType.HasValue) return CastingType.Value;
            return IsArcane ? SphereCastingType.Arcane : SphereCastingType.Divine;
        }

        public void SetCastingType(SphereCastingType type)
        {
            CastingType = type;
            IsArcane = (type == SphereCastingType.Arcane);
        }

        public bool IsPreparedCaster => PreparedCaster;

        public int GetDrawbackCount()
        {
            int count = 0;
            if (VerbalCasting) count += 1;
            count += Math.Max(0, Math.Min(2, SomaticRank));
            if (PreparedCaster) count += 1;
            if (EmotionalCasting) count += 1;
            return count;
        }

        public int GetBoonCount()
        {
            int count = 0;
            if (BoonEmpowered) count += 1;
            if (BoonDeathful) count += 1;
            return count;
        }

        public int GetUnspentDrawbackCount()
        {
            return Math.Max(0, GetDrawbackCount() - GetBoonCount() * 2);
        }

        public void ApplyWizardStandardPreset()
        {
            CastingAbility = StatType.Intelligence;
            SetCastingType(SphereCastingType.Arcane);
            VerbalCasting = true;
            SomaticRank = 2;
            PreparedCaster = true;
            EmotionalCasting = false;
            BoonEmpowered = false;
            BoonDeathful = false;
        }

        public int GetAllocated(string sphereId)
        {
            if (PreparedAllocations == null || string.IsNullOrEmpty(sphereId)) return 0;
            return PreparedAllocations.TryGetValue(sphereId, out int v) ? Math.Max(0, v) : 0;
        }

        public int GetSpent(string sphereId)
        {
            if (PreparedSpent == null || string.IsNullOrEmpty(sphereId)) return 0;
            return PreparedSpent.TryGetValue(sphereId, out int v) ? Math.Max(0, v) : 0;
        }

        public int GetTotalAllocated()
        {
            if (PreparedAllocations == null) return 0;
            int sum = 0;
            foreach (var kv in PreparedAllocations) sum += Math.Max(0, kv.Value);
            return sum;
        }

        public int GetRemainingPrepared(string sphereId)
        {
            return Math.Max(0, GetAllocated(sphereId) - GetSpent(sphereId));
        }

        public bool SetAllocation(string sphereId, int amount, int maxPool)
        {
            if (string.IsNullOrEmpty(sphereId)) return false;
            if (PreparedAllocations == null) PreparedAllocations = new Dictionary<string, int>();
            int currentOther = GetTotalAllocated() - GetAllocated(sphereId);
            int clamped = Math.Max(0, Math.Min(amount, Math.Max(0, maxPool - currentOther)));
            PreparedAllocations[sphereId] = clamped;
            return true;
        }

        public void EnsurePendingAllocations()
        {
            if (PendingPreparedAllocations != null) return;
            PendingPreparedAllocations = new Dictionary<string, int>();
            if (PreparedAllocations != null)
            {
                foreach (var kv in PreparedAllocations)
                    PendingPreparedAllocations[kv.Key] = Math.Max(0, kv.Value);
            }
        }

        public int GetPendingAllocated(string sphereId)
        {
            EnsurePendingAllocations();
            if (string.IsNullOrEmpty(sphereId)) return 0;
            return PendingPreparedAllocations.TryGetValue(sphereId, out int v) ? Math.Max(0, v) : 0;
        }

        public int GetTotalPendingAllocated()
        {
            EnsurePendingAllocations();
            int sum = 0;
            foreach (var kv in PendingPreparedAllocations) sum += Math.Max(0, kv.Value);
            return sum;
        }

        public bool SetPendingAllocation(string sphereId, int amount, int maxPool)
        {
            if (string.IsNullOrEmpty(sphereId)) return false;
            EnsurePendingAllocations();
            int currentOther = GetTotalPendingAllocated() - GetPendingAllocated(sphereId);
            int clamped = Math.Max(0, Math.Min(amount, Math.Max(0, maxPool - currentOther)));
            PendingPreparedAllocations[sphereId] = clamped;
            return true;
        }

        public bool HasPendingAllocationChanges()
        {
            EnsurePendingAllocations();
            foreach (var sid in SphereIds.AllSpheres)
            {
                if (GetAllocated(sid) != GetPendingAllocated(sid))
                    return true;
            }
            return false;
        }

        public void RecordPreparedSpend(string sphereId, int amount)
        {
            if (amount <= 0 || string.IsNullOrEmpty(sphereId)) return;
            if (PreparedSpent == null) PreparedSpent = new Dictionary<string, int>();
            PreparedSpent[sphereId] = GetSpent(sphereId) + amount;
        }

        public void ResetOnRest(int maxPool)
        {
            if (PreparedSpent == null) PreparedSpent = new Dictionary<string, int>();
            PreparedSpent.Clear();
            if (PreparedAllocations == null) PreparedAllocations = new Dictionary<string, int>();
            if (PendingPreparedAllocations != null)
            {
                PreparedAllocations.Clear();
                foreach (var kv in PendingPreparedAllocations)
                    PreparedAllocations[kv.Key] = Math.Max(0, kv.Value);
            }
            int total = GetTotalAllocated();
            if (total > maxPool)
            {
                int excess = total - maxPool;
                foreach (var key in PreparedAllocations.Keys.ToArray())
                {
                    if (excess <= 0) break;
                    int cur = PreparedAllocations[key];
                    int take = Math.Min(cur, excess);
                    PreparedAllocations[key] = cur - take;
                    excess -= take;
                }
            }
            else if (total == 0 && maxPool > 0 && Owner != null && SpheresCore.HasDestructionSphere(Owner))
            {
                PreparedAllocations[SphereIds.Destruction] = maxPool;
            }
            PendingPreparedAllocations = new Dictionary<string, int>(PreparedAllocations);
        }
    }


class SpheresCore {
 public static object SpellPoolResource=new object();
 public static bool HasDestructionSphere(object o)=>true;
}
class Resources { public int Calls; public void Restore(object r){ Calls++; } }
class Unit { public Resources Resources=new Resources(); public Unit Descriptor=>this; }
static class SpheresRules {
 public static int GetSpellPoolMax(Unit u)=>16;
internal static int GetUnspentDrawbackPoolBonus(int unspentDrawbacks, int totalSphereLevels)
        {
            if (unspentDrawbacks <= 0 || totalSphereLevels <= 0) return 0;
            switch (unspentDrawbacks)
            {
                case 1: return 1 + totalSphereLevels / 6;
                case 2: return 1 + totalSphereLevels / 3;
                case 3: return (totalSphereLevels + 1) / 2;
                case 4: return 1 + (totalSphereLevels * 2) / 3;
                default: return totalSphereLevels; // 5+ drawbacks: +1 per spherecaster level
            }
        }

}
static class Incanter { public static void SetCastingStat(Unit u,UnitPartSpheres p, StatType t){ p.CastingAbility=t; } }
UnitPartSpheres benchPart=new UnitPartSpheres();
Unit benchUnit=new Unit();
void Feedback(string s){}
void DrawTradition(){}
void Refresh(bool reset){}
private enum Prompt { None, Wizard, Lock }
private Prompt prompt;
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
private void EditTradition(Action edit)
        {
            if(benchPart.TraditionLocked)return;
            prompt=Prompt.None;
            edit();
            Feedback("");
            DrawTradition();
        }
private sealed class SphereAllocationEdit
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

class SimpleBlueprint { public string AssetGuid; }
class BlueprintsCache {
 public int calls;
 public Dictionary<string,SimpleBlueprint> data=new Dictionary<string,SimpleBlueprint>();
 public SimpleBlueprint Load(string id){ calls++;return data.TryGetValue(id,out var b)?b:null; }
}
static class ModEntry { public static void LogSpellDiagnostic(string s){} }
static SimpleBlueprint[] CachedBooks=new SimpleBlueprint[0];
private sealed class RecognitionPass
        {
            private readonly Dictionary<BlueprintGuid, SimpleBlueprint> resolved =
                new Dictionary<BlueprintGuid, SimpleBlueprint>();
            internal int Requests, Hits, Checked, Pickers, Added;
            internal long PreloadMs, BooksMs, SnapshotMs, CheckTicks, InjectTicks, SlowTicks;
            internal BlueprintGuid SlowSelection;
            internal readonly Stopwatch Clock = Stopwatch.StartNew();

            internal SimpleBlueprint Resolve(BlueprintsCache cache, BlueprintGuid id)
            {
                Requests++;
                if (resolved.TryGetValue(id, out var previous)) { Hits++; return previous; }
                var result = cache.Load(id);
                if (result != null && result.AssetGuid == id) resolved[id] = result;
                return result;
            }

            internal void Observe(BlueprintGuid id, long start, bool injection)
            {
                long delta = Stopwatch.GetTimestamp() - start;
                if (injection) InjectTicks += delta; else CheckTicks += delta;
                if (delta > SlowTicks) { SlowSelection = id; SlowTicks = delta; }
            }

            private static long Ms(long ticks) => ticks * 1000 / Stopwatch.Frequency;
            internal void Report()
            {
                ModEntry.LogSpellDiagnostic($"CotW startup | Spellbook recognition ms={Clock.ElapsedMilliseconds}" +
                    $" preload={PreloadMs} books={BooksMs} snapshot={SnapshotMs} check={Ms(CheckTicks)} inject={Ms(InjectTicks)}" +
                    $" selections={Checked} pickers={Pickers} booksFound={CachedBooks.Length} added={Added}" +
                    $" requests={Requests} reused={Hits} slowest={SlowSelection}/{Ms(SlowTicks)}ms");
            }
        }

static int count;
static void Check(bool ok){ if(!ok)throw new Exception("assertion "+count);count++; }
public static string Replay(string[] ids){
 var cache=new BlueprintsCache();
 foreach(var id in ids)cache.data[id]=new SimpleBlueprint{AssetGuid=id};
 var baseline=ids.Select(cache.Load).ToArray();
 int before=cache.calls;cache.calls=0;
 var pass=new RecognitionPass();
 var results=ids.Select(id=>pass.Resolve(cache,id)).ToArray();
 Check(baseline.SequenceEqual(results));
 Check(pass.Hits==ids.Length-cache.data.Count && cache.calls==cache.data.Count);
 return before+" -> "+cache.calls+" calls, same objects in same order";
}
public static int Run(){
 count=0;
 var view=new LocalFolioTests();
 var p=view.benchPart;
 const string a=SphereIds.Destruction,b=SphereIds.Creation,c=SphereIds.General;
 p.BoonEmpowered=true;
 Check(p.GetUnspentDrawbackCount()==2&&SpheresRules.GetUnspentDrawbackPoolBonus(2,10)==4);
 p.SomaticRank=1;
 Check(SpheresRules.GetUnspentDrawbackPoolBonus(p.GetUnspentDrawbackCount(),10)==2);
 p.BoonDeathful=true;
 view.prompt=Prompt.Lock; view.ConfirmTradition();
 Check(!p.TraditionLocked && view.benchUnit.Resources.Calls==0);
 view.EditTradition(()=>p.CastingAbility=StatType.Wisdom);
 Check(view.prompt==Prompt.None);
 view.prompt=Prompt.Wizard;view.ConfirmTradition();
 Check(!p.TraditionLocked && p.GetBoonCount()==0 && p.GetDrawbackCount()==4 && p.CastingAbility==StatType.Intelligence);
 view.ConfirmTradition(); Check(!p.TraditionLocked);
 view.prompt=Prompt.Lock;view.ConfirmTradition(); view.ConfirmTradition();
 view.EditTradition(()=>p.PreparedCaster=false);
 Check(p.TraditionLocked && p.PreparedCaster && view.benchUnit.Resources.Calls==1 && p.GetAllocated(a)==16);
 p.RecordPreparedSpend(a,3);
 p.SetPendingAllocation(a,9,16);p.SetPendingAllocation(b,5,16);
 var e=new SphereAllocationEdit(p);
 e.Adjust(c,int.MaxValue,16);
 Check(p.GetPendingAllocated(c)==2 && e.Changed && e.Free(16)==0);
 Check(p.GetSpent(a)==3&&p.GetRemainingPrepared(a)==13 && p.GetAllocated(c)==0);
 Check(e.Restore(true,16)&&!p.HasPendingAllocationChanges());
 Check(e.Restore(false,16)&&p.GetPendingAllocated(b)==5&&p.GetPendingAllocated(a)==9&&!e.Changed);
 Check(!e.Restore(true,12)&&p.GetTotalPendingAllocated()==14);
 p.PendingPreparedAllocations["Other"]=2;
 Check(!e.Restore(true,16)&&p.GetPendingAllocated("Other")==2);
 p.PendingPreparedAllocations.Remove("Other");
 var rnd=new Random(178);
 for(int i=0;i<400;i++){
  e.Adjust(SphereIds.AllSpheres[rnd.Next(5)],rnd.Next(-4,7),16);
  Check(p.GetTotalPendingAllocated()<=16&&p.GetRemainingPrepared(a)==13&&p.PreparedSpent.Count==1);
 }
 Check(e.Restore(false,16));p.ResetOnRest(16);
 Check(p.GetAllocated(a)==9&&p.GetRemainingPrepared(b)==5&&p.GetSpent(a)==0);
 p.PreparedCaster=false;e.Adjust(b,2,16);
 Check(!e.Restore(true,16)&&p.GetPendingAllocated(b)==5);
 var cache=new BlueprintsCache();var pass=new RecognitionPass();
 pass.PreloadMs=pass.BooksMs=pass.SnapshotMs=0;pass.Checked=pass.Pickers=pass.Added=0;pass.Observe("x",Stopwatch.GetTimestamp(),true);pass.Report();Check(pass.Resolve(cache,"x")==null);
 var one=cache.data["x"]=new SimpleBlueprint{AssetGuid="x"};
 Check(pass.Resolve(cache,"x")==one&&pass.Resolve(cache,"x")==one&&cache.calls==2);
 var two=cache.data["x"]=new SimpleBlueprint{AssetGuid="x"};
 Check(new RecognitionPass().Resolve(cache,"x")==two);
 return count;
}
}
