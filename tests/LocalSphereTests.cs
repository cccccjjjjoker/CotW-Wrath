using System;
using System.Collections.Generic;
using System.Linq;
public static class LocalSphereTests {
internal enum Size {Small,Medium,Large,Huge,Gargantuan,Colossal}
internal class UnitDescriptor {public bool HasFact(object o) => true;}
internal class BlueprintItemWeapon {public object Type = new object();}
static readonly object DividedCreationTalent = new object();
static bool HasDividedCreation(UnitDescriptor u)=>true;
static int GetWeaponVolumeQuarters(object o)=>8;
static int GetMaxVolumeQuarters(UnitDescriptor u,string s,bool large)=>large?64:32;
internal class SphereAbilityRecipe {
public string TemplateKey;
public Dictionary<string,string> Selections=new Dictionary<string,string>();
public HashSet<string> Flags=new HashSet<string>();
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
}
        internal const string TemplateEquip = "CreateEquip";
        internal const string TemplateAmmo = "CreateAmmo";
        internal const string TemplateDropObject = "CreateDropObject";
        internal const string TemplateDropWeapon = "CreateDropWeapon";
        internal const string TemplateGas = "CreateGas";
        internal const string TemplateAcidSplash = "CreateAcidSplash";
        internal const string TemplatePlasmaCurrent = "CreatePlasmaCurrent";
        internal const string TemplateAlterDestroy = "AlterDestroy";
        internal const string TemplateAlterRepair = "AlterRepair";
        internal const string TemplateAlterMaterial = "AlterMaterial";
        internal const string TemplateAlterForge = "AlterForge";
        internal const string TemplateAlterBurst = "AlterBurst";
        internal const string TemplateAlterSize = "AlterSize";
        internal const string TemplateAlterMaterialBody = "AlterMaterialBody";
        internal static bool SupportsAlterBurstMode(string templateKey)
            => templateKey == TemplateAlterDestroy || templateKey == TemplateAlterRepair
            || templateKey == TemplateAlterMaterial || templateKey == TemplateAlterForge
            || templateKey == TemplateAlterSize;
        internal static int GetAcidSplashDiceCount(int cl)
            => 1 + Math.Max(0, cl) / 2;
        internal static int GetSizeInSmallObjects(Size size)
        {
            switch (size)
            {
                case Size.Small: return 1;
                case Size.Medium: return 2;
                case Size.Large: return 4;
                case Size.Huge: return 8;
                case Size.Gargantuan: return 16;
                case Size.Colossal: return 32;
                default: return 1;
            }
        }
        internal static (Size ObjectSize, int Count) ResolveDropObjectSizeAndCount(
            UnitDescriptor unit, SphereAbilityRecipe recipe, string matId, int effectiveCl, bool larger)
        {
            int maxSmall = Math.Max(1, effectiveCl) * (larger ? 2 : 1);
            Size maxSize = GetDropObjectSize(effectiveCl, larger);
            bool hasDivided = unit != null && DividedCreationTalent != null && unit.HasFact(DividedCreationTalent);
            if (!hasDivided || recipe == null)
                return (maxSize, 1);

            string sizeStr = recipe.GetSelection("DropSize", "");
            if (string.IsNullOrEmpty(sizeStr) || sizeStr == "Max" || !Enum.TryParse(sizeStr, out Size chosen))
                return (maxSize, 1);

            int unitSmall = GetSizeInSmallObjects(chosen);
            if (unitSmall > maxSmall)
                return (maxSize, 1);

            // No cap on divided creation count per user design
            int count = recipe.HasFlag("SingleDrop") ? 1 : Math.Max(1, maxSmall / unitSmall);
            return (chosen, count);
        }

        internal static Size GetDropObjectSize(int effectiveCl, bool larger)
        {
            int smallCount = Math.Max(1, effectiveCl) * (larger ? 2 : 1);
            if (smallCount >= 64) return Size.Colossal;
            if (smallCount >= 32) return Size.Colossal;
            if (smallCount >= 16) return Size.Gargantuan;
            if (smallCount >= 8) return Size.Huge;
            if (smallCount >= 4) return Size.Large;
            if (smallCount >= 2) return Size.Medium;
            return Size.Small;
        }
        internal static int ResolveDropWeaponCount(UnitDescriptor unit, BlueprintItemWeapon bpWeapon, string matId, bool larger, SphereAbilityRecipe recipe = null)
        {
            if (recipe?.HasFlag("SingleDrop") == true || unit == null || bpWeapon?.Type == null || !HasDividedCreation(unit))
                return 1;
            int volQ = Math.Max(1, GetWeaponVolumeQuarters(bpWeapon.Type));
            int maxVolQ = GetMaxVolumeQuarters(unit, matId, larger);
            return Math.Max(1, maxVolQ / volQ);
        }
        internal static int CalculateRecipeCost(UnitDescriptor unit, SphereAbilityRecipe recipe)
        {
            if (recipe == null) return 1;
            int cost = 1; // Base Create cost
            if (recipe.HasFlag("NoConcentration")) cost += 1;
            if (recipe.HasFlag("Larger")) cost += 1;
            if (recipe.HasFlag("Lengthened")) cost += 1;
            if (recipe.HasFlag("Acidic")) cost += 1;
            if (recipe.HasFlag("Plasma")) cost += 1;
            if (recipe.TemplateKey == TemplateGas && recipe.HasFlag("Condensed")) cost += 1;
            if (recipe.TemplateKey == TemplateAcidSplash)
            {
                cost += 1; // Acidic Creation surcharge (2 SP total base)
                if (recipe.HasFlag("AcidSplashGround")) cost += 1;
            }
            if ((recipe.TemplateKey == TemplateAlterBurst || (SupportsAlterBurstMode(recipe.TemplateKey) && recipe.HasFlag("AlterBurstMode")))
                && recipe.HasFlag("BurstWide"))
                cost += 1;
            if (recipe.TemplateKey == TemplateAlterSize && recipe.HasFlag("SizeBoost")) cost += 1;
            if (recipe.HasFlag("FleshLiving")
                && (recipe.TemplateKey == TemplateAlterDestroy || recipe.TemplateKey == TemplateAlterRepair || recipe.TemplateKey == TemplateAlterSize))
                cost += 1;
            return Math.Max(0, cost);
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

static int passed;
static void Check(bool ok,string name) {if(!ok)throw new Exception(name); passed++;}
public static int Run(){
var u=new UnitDescriptor();var r=new SphereAbilityRecipe();var w=new BlueprintItemWeapon();
foreach(var flag in new[]{true,false})foreach(var other in new[]{true,false}) {
r.TemplateKey=TemplateDropWeapon;
r.SetFlag("Plasma",flag);r.SetFlag("Acidic",other);
Check(CalculateRecipeCost(u,r)==1+(flag?1:0)+(other?1:0),"SP");
}
r=new SphereAbilityRecipe{TemplateKey=TemplateAcidSplash};
Check(CalculateRecipeCost(u,r)==2,"splash");r.SetFlag("AcidSplashGround",true);
Check(CalculateRecipeCost(u,r)==3,"pool");
foreach(int cl in new[]{1,2,3,6,10,19,20,30})Check(GetAcidSplashDiceCount(cl)==1+cl/2,"acid dice");
foreach(bool mass in new[]{true,false}) {
r=new SphereAbilityRecipe();
foreach(string side in new[]{"Enemy","Ally","Both","Enemy","Both",""}) {
SetSide(r,mass,side);
Check(Side(r,mass)==side,"side");
Check(!(r.HasFlag("MassEnemies") && r.HasFlag("MassBoth")),"exclusive");
Check(r.HasFlag(mass?"Mass":"AlterBurstMode")==(side!=""),"enabled");
}
}
r=new SphereAbilityRecipe();r.SetFlag("Mass",true);Check(Side(r,true)=="Ally","legacy ally");r.SetFlag("MassEnemies",true);Check(Side(r,true)=="Enemy","legacy enemy");
foreach(var single in new[]{false,true})foreach(var larger in new[]{false,true}){
r=new SphereAbilityRecipe();r.SetFlag("SingleDrop",single);
Check(ResolveDropWeaponCount(u,w,"Wood",larger,r)==(single?1:(larger?8:4)),"weapon");
foreach(int cl in new[]{1,2,5,10,20})foreach(Size size in Enum.GetValues(typeof(Size))){
r.SetSelection("DropSize",size.ToString());
var drop=ResolveDropObjectSizeAndCount(u,r,"Wood",cl,larger);
int sizeBudget=cl*(larger?2:1);int need=1<<(int)size;
Check(drop.Count==(single?1:Math.Max(1,sizeBudget/need)),"count");
if(need<=sizeBudget)Check(drop.ObjectSize==size,"size");
}}
return passed;
}}
